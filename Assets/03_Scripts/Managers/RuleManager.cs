using System.Collections.Generic;
using Fusion;
using Pawntom.Network;
using Pawntom.Stage;
using UnityEngine;

/// <summary>
/// RuleManager
///
/// 담당:
/// - 탈출 관련 게임 규칙 관리
/// - 조건 만족시 GameManager에 레벨 클리어 요청
///
/// 특징:
/// - Map Scene 안의 빈 오브젝트에 NetworkObject와 같이 붙임
/// 클리어 조건:
/// 1. 본부 공간 안에 살아있는 플레이어가 최소 1명 이상 있음
/// 2. 팀원 중 최소 1명 이상이 전설의 캣닢을 소지 중
/// 3. 출발 버튼 상호작용 성공
///
/// 네트워크:
/// - 판정은 상태 권한(호스트)에서만(<see cref="DepartureRule"/>). 요청자(RpcInfo.Source)의 생존·쿨다운도 다시 본다.
/// - 클리어 결과는 [Networked] <see cref="IsLevelCleared"/> 하나로 알린다. 모든 피어(늦은 참가자 포함)가 Render 에서 값을 보고
///   <see cref="GameManager.EscapeSuccess"/> 를 정확히 1회 부른다(<see cref="OneShotLatch"/>). RPC 로만 알리면 늦은 참가자가 받지 못한다.
/// - 출발 거부 사유는 요청자에게만 RPC 로 통지하고, 그 수신 쪽에서 <see cref="DepartureRejected"/>/<see cref="DepartureRejectedNoExit"/> 가 발생한다.
///
/// 스테이지 결과(정식 맵 — 튜토리얼은 제외, 기존 흐름 그대로):
/// - 상태 권한: 호스트가 한 번만 정한다(<see cref="StageOutcomeRule"/>). 성공 = 출발 승인 순간(IsLevelCleared 를 쓰는 같은 틱)에
///   생존자 가방 + 본부 구역 바닥 아이템을 <see cref="StageSettlement"/> 로 정산해 함께 쓴다. 실패 = 호스트 FixedUpdateNetwork 에서
///   스폰된 인원 ≥1 · 생존 0. 실패 정산은 0. 정해진 결과는 바뀌지 않는다.
/// - 모든 피어(늦게 보는 피어 포함)는 Render 에서 결과를 1회 소비한다 → GameManager.EscapeSuccess(snapshot)/MissionFailed(snapshot)
///   → <see cref="StageResultReady"/>. 나중에 생긴 UI 는 <see cref="TryGetResult"/> 로 읽는다.
/// - 결과 뒤: 출발 요청 무시, 플레이어 피해 무시(<see cref="IsStageResultLocked"/>), <see cref="RequestReturnToLobby"/> 로 세션 종료.
/// </summary>
public class RuleManager : NetworkBehaviour
{
    /// <summary>
    /// 씬에서 접근하기 위한 간단한 싱글톤 참조
    /// 단, 네트워크 상태 자체는 [Networked] 값으로 동기화됨
    /// </summary>
    public static RuleManager Instance { get; private set; }

    /// <summary>
    /// 내가 누른 출발이 캣닢이 없어 거부됐을 때(출발 버튼을 누른 피어에서만). 튜토리얼 안내 등 외부 관찰용.
    /// </summary>
    public static event System.Action DepartureRejectedNoExit;

    /// <summary>내가 누른 출발이 거부됐을 때(출발 버튼을 누른 피어에서만). 모든 거부 사유.</summary>
    public static event System.Action<DepartureVerdict> DepartureRejected;

    /// <summary>
    /// 정식 스테이지 결과(성공·실패)가 이 피어에 처음 보였을 때 1회(모든 피어, 늦게 보는 피어 포함). 튜토리얼에서는 발행하지 않는다.
    /// GameManager 가 Result 상태로 바뀐 뒤에 온다. 이미 지나간 뒤 생긴 UI 는 <see cref="TryGetResult"/> 를 쓴다.
    /// </summary>
    public static event System.Action<StageResultSnapshot> StageResultReady;

    /// <summary>로비 복귀 시 로비에 띄우는 안내(오류가 아닌 정상 종료).</summary>
    public const string StageEndedMessage = "작전이 끝났습니다.";

    /// <summary>결과가 정해져 플레이어 피해를 받지 않는 상태인가(상태 권한 쪽 피해 판정용). 튜토리얼에서는 항상 false.</summary>
    public static bool IsStageResultLocked
    {
        get { return Instance != null && Instance.HasDecidedResult; }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        DepartureRejectedNoExit = null;
        DepartureRejected = null;
        StageResultReady = null;
    }

    [Header("Required")]
    [SerializeField] private MainbaseZone headquartersZone;

    [Header("Item")]
    [SerializeField] private int exitItemId = 1;

    [Header("Request")]
    [Tooltip("같은 플레이어의 출발 요청 사이 최소 간격(초). 연타로 판정·통지가 쌓이지 않게")]
    [SerializeField, Min(0f)] private float departureCooldownSeconds = 0.5f;

    [Header("Result")]
    [Tooltip("호스트가 '로비로'를 누른 뒤 클라이언트에게 종료 통지가 나갈 시간을 두고 자기 세션을 끝내기까지(초, 비배율 시간)")]
    [SerializeField, Min(0f)] private float hostLeaveDelaySeconds = LobbyReturnRule.DefaultHostLeaveDelaySeconds;

    /// <summary>
    /// 출발이 시작되었는지 여부
    ///
    /// true가 되면 모든 클라이언트에서 출발 연출, UI 변경 등을 할 수 있음
    /// </summary>
    [Networked] public NetworkBool IsDepartureStarted { get; private set; }

    /// <summary>
    /// 레벨 클리어가 확정되었는지 여부
    ///
    /// true가 되면 모든 클라이언트가 같은 결과 상태를 바라보게 됨
    /// </summary>
    [Networked] public NetworkBool IsLevelCleared { get; private set; }

    // ── 스테이지 결과(호스트만 쓴다). 한 오브젝트의 같은 틱 값이라 클라이언트는 클리어와 정산을 같은 스냅샷에서 본다. ──
    [Networked] private int ResultOutcomeRaw { get; set; }
    [Networked] private int ResultBaseTotal { get; set; }
    [Networked] private int ResultFinalTotal { get; set; }
    [Networked] private NetworkBool ResultBonusApplied { get; set; }
    [Networked] private int ResultRowCount { get; set; }
    [Networked] private int ResultSpawnedPlayers { get; set; }
    [Networked] private int ResultAlivePlayers { get; set; }

    /// <summary>정산 줄 4 × (ItemId, Count, Value).</summary>
    [Networked, Capacity(StageResultSnapshot.PackedRowsLength)]
    private NetworkArray<int> ResultRows => default;

    private readonly OneShotLatch _clearedLatch = new OneShotLatch();
    private readonly OneShotLatch _resultLatch = new OneShotLatch();
    private readonly int[] _packedRows = new int[StageResultSnapshot.PackedRowsLength];
    private readonly List<SettlementItem> _settlementItems = new List<SettlementItem>(16);
    private RequestCooldown _cooldown;
    private bool _isTutorialScene;
    private bool _hasConsumedResult;
    private StageResultSnapshot _consumedResult;
    private bool _returnRequested;

    /// <summary>정식 스테이지 결과 판정을 하는가(튜토리얼 씬·연출 세션이면 하지 않는다).</summary>
    private bool StageResultsActive
    {
        get { return !_isTutorialScene && !ScriptedSessionMode.IsActive; }
    }

    /// <summary>네트워크에 결과가 정해져 있는가(스폰 전이면 false).</summary>
    public bool HasDecidedResult
    {
        get { return Object != null && Object.IsValid && StageResultSnapshot.ToOutcome(ResultOutcomeRaw) != StageResultOutcome.None; }
    }

    private void Awake()
    {
        Instance = this;
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    /// <summary>
    /// Fusion에서 NetworkObject가 Spawn된 뒤 호출
    /// </summary>
    public override void Spawned()
    {
        _clearedLatch.Reset();
        _resultLatch.Reset();
        _hasConsumedResult = false;
        _consumedResult = default;
        _returnRequested = false;
        _isTutorialScene = gameObject.scene.name == SceneNames.DemoTutorialMap;
        _cooldown = new RequestCooldown(HostRequesters.SecondsToTicks(Runner, departureCooldownSeconds));

        if (!Object.HasStateAuthority)
        {
            return;
        }

        IsDepartureStarted = false;
        IsLevelCleared = false;
        WriteResult(default);
    }

    /// <summary>
    /// 출발 버튼을 눌렀을 때 호출
    /// 조건 불만족시 메세지 출력
    /// </summary>
    public bool AnyPlayerHasExitItem
    {
        get { return exitItemId > InventoryManager.EmptySlot && InventoryManager.HasAnyPlayerItem(exitItemId); }
    }

    public override void Despawned(NetworkRunner runner, bool hasState)
    {
        _cooldown?.Clear();
    }

    /// <summary>
    /// 상태 권한(호스트): 전원 사망 실패 판정. 스폰된 플레이어 ≥1 · 생존 0 이면 결과를 Failure 로 한 번 쓴다.
    /// </summary>
    public override void FixedUpdateNetwork()
    {
        if (!Object.HasStateAuthority || !StageResultsActive)
        {
            return;
        }

        StageOutcome current = (StageOutcome)(int)StageResultSnapshot.ToOutcome(ResultOutcomeRaw);

        if (StageOutcomeRule.IsDecided(current))
        {
            return;
        }

        StageHeadcount headcount = CountPlayers();
        StageOutcome next = StageOutcomeRule.Evaluate(current, false, headcount.Spawned, headcount.Alive);

        if (next != StageOutcome.Failure)
        {
            return;
        }

        WriteResult(StageResultSnapshot.Failure(headcount.Spawned, headcount.Alive));
        Debug.Log($"[RuleManager] 작전 실패: 전원 사망 ({headcount.Alive}/{headcount.Spawned})");
    }

    /// <summary>
    /// 모든 피어: 클리어·결과가 이 피어에 처음 보이는 순간 1회 처리(늦은 참가자는 첫 Render 에서).
    /// 정식 결과가 있으면 그쪽이 처리하고, 결과 없이 클리어만 있으면(튜토리얼) 기존 EscapeSuccess() 를 부른다.
    /// </summary>
    public override void Render()
    {
        bool resultDecided = StageResultSnapshot.ToOutcome(ResultOutcomeRaw) != StageResultOutcome.None;

        if (_resultLatch.Observe(resultDecided))
        {
            ConsumeStageResult();
        }

        if (!_clearedLatch.Observe(IsLevelCleared) || resultDecided)
        {
            return;
        }

        Debug.Log("[RuleManager] 레벨 클리어 반영 — 결과 처리");

        if (GameManager.Instance != null)
        {
            GameManager.Instance.EscapeSuccess();
        }
        else
        {
            Debug.LogError("[RuleManager] GameManager.Instance가 없습니다.");
        }
    }

    /// <summary>
    /// 출발 버튼을 눌렀을 때 호출
    /// 조건 만족 시 팀 전체 레벨 클리어를 시도. 결과는 <see cref="IsLevelCleared"/> 또는 거부 이벤트로 온다.
    /// </summary>
    public void RequestDeparture()
    {
        Debug.Log("[RuleManager] 출발 요청");

        if (Object == null || !Object.IsValid)
        {
            Debug.LogWarning("[RuleManager] 네트워크에 스폰되지 않아 출발 요청을 보낼 수 없습니다.");
            return;
        }

        if (HasDecidedResult)
        {
            Debug.Log("[RuleManager] 스테이지 결과가 이미 정해져 출발 요청을 보내지 않습니다.");
            return;
        }

        // 실제 판정은 StateAuthority에서만 실행
        if (Object.HasStateAuthority)
        {
            TryStartDeparture(Runner.LocalPlayer);
        }
        else
        {
            RPC_RequestDeparture();
        }
    }

    /// <summary>
    /// 클라이언트가 StateAuthority에게 출발 판정을 요청
    /// </summary>
    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    private void RPC_RequestDeparture(RpcInfo info = default)
    {
        TryStartDeparture(info.Source);
    }

    /// <summary>
    /// 실제 출발 조건을 검사(상태 권한)
    /// 성공 시 팀 전체 레벨 클리어로 처리
    /// </summary>
    private void TryStartDeparture(PlayerRef requester)
    {
        if (!Object.HasStateAuthority)
        {
            return;
        }

        bool configValid = true;

        if (exitItemId <= InventoryManager.EmptySlot)
        {
            Debug.LogError("[RuleManager] Exit Item Id가 잘못 설정되었습니다. 0은 빈 슬롯입니다.");
            configValid = false;
        }

        if (headquartersZone == null)
        {
            Debug.LogError("[RuleManager] HeadquartersZone이 연결되지 않았습니다.");
            configValid = false;
        }

        int tick = Runner.Tick.Raw;
        bool requesterValid = HostRequesters.TryResolvePlayer(requester, out PlayerData player);
        // 실패가 먼저 정해졌어도 출발은 받지 않는다(결과는 바뀌지 않는다).
        bool alreadyCleared = IsLevelCleared || HasDecidedResult;
        bool evaluateConditions = configValid && !alreadyCleared;

        var facts = new DepartureFacts
        {
            AlreadyCleared = alreadyCleared,
            ConfigValid = configValid,
            RequesterValid = requesterValid,
            RequesterDead = requesterValid && player.IsDead,
            CoolingDown = _cooldown != null && _cooldown.IsCoolingDown(HostRequesters.Key(requester), tick),
            AnyAlivePlayerInHeadquarters = evaluateConditions && headquartersZone.HasAnyAlivePlayerInZone(),
            HasExitItem = evaluateConditions && InventoryManager.HasAnyPlayerItem(exitItemId),
        };

        DepartureVerdict verdict = DepartureRule.Evaluate(facts);

        if (verdict == DepartureVerdict.AlreadyCleared)
        {
            // 중복 요청: 결과는 이미 상태로 퍼져 있다. 통지하지 않는다.
            Debug.Log("[RuleManager] 이미 레벨 클리어 처리됨");
            return;
        }

        if (verdict != DepartureVerdict.CoolingDown)
        {
            _cooldown?.Record(HostRequesters.Key(requester), tick);
        }

        if (verdict != DepartureVerdict.Accepted)
        {
            Debug.Log($"[RuleManager] 출발 거부: {verdict} (본부 안 생존자 {facts.AnyAlivePlayerInHeadquarters}, 캣닢 {facts.HasExitItem})");
            NotifyRejected(requester, verdict);
            return;
        }

        IsDepartureStarted = true;

        if (StageResultsActive)
        {
            // 클리어와 같은 틱에 정산을 쓴다 — 클라이언트는 둘을 같은 스냅샷에서 본다.
            StageResultSnapshot result = BuildSuccessResult();
            WriteResult(result);
            Debug.Log($"[RuleManager] 탈출 성공 정산: {result}");
        }

        IsLevelCleared = true;

        Debug.Log("[RuleManager] 출발 성공. 팀 전체 레벨 클리어!");
        // 결과 처리(EscapeSuccess)는 Render 의 변경 감지가 모든 피어에서 1회 한다.
    }

    private void NotifyRejected(PlayerRef requester, DepartureVerdict verdict)
    {
        if (requester == Runner.LocalPlayer)
        {
            RaiseRejected(verdict);
        }
        else if (requester != PlayerRef.None)
        {
            RPC_NotifyDepartureRejected(requester, (int)verdict);
        }
    }

    /// <summary>요청자에게만: 출발 거부 사유.</summary>
    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void RPC_NotifyDepartureRejected([RpcTarget] PlayerRef target, int verdict)
    {
        RaiseRejected((DepartureVerdict)verdict);
    }

    private static void RaiseRejected(DepartureVerdict verdict)
    {
        Debug.Log($"[RuleManager] 내 출발 요청 거부됨: {verdict}");

        DepartureRejected?.Invoke(verdict);

        if (verdict == DepartureVerdict.NoExitItem)
        {
            DepartureRejectedNoExit?.Invoke();
        }
    }

    // ───────────────────────────── 스테이지 결과 ─────────────────────────────

    /// <summary>
    /// 이 피어가 이미 본 스테이지 결과. <see cref="StageResultReady"/> 가 지나간 뒤 생긴 UI 가 읽는다.
    /// 결과가 아직 이 피어에 반영되지 않았거나 튜토리얼이면 false.
    /// </summary>
    public bool TryGetResult(out StageResultSnapshot result)
    {
        result = _consumedResult;
        return _hasConsumedResult;
    }

    /// <summary>
    /// 결과 화면의 "로비로". 결과 전에는 아무것도 하지 않는다. 중복 호출 안전.
    /// 호스트: 클라이언트 전원에게 정상 종료를 알리고, 통지가 나갈 시간(hostLeaveDelaySeconds, 비배율)을 둔 뒤 자기도 나간다.
    /// 클라이언트: 자기만 나간다. 종료·로비 씬 로드는 NetworkManager/GameManager 의 기존 정리 경로가 한다.
    /// </summary>
    public void RequestReturnToLobby()
    {
        if (Object == null || !Object.IsValid)
        {
            Debug.LogWarning("[RuleManager] 네트워크에 스폰되지 않아 로비 복귀를 처리할 수 없습니다.");
            return;
        }

        LobbyReturnAction action = LobbyReturnRule.OnRequest(HasDecidedResult, _returnRequested, Object.HasStateAuthority);

        switch (action)
        {
            case LobbyReturnAction.NotifyClientsThenLeave:
                _returnRequested = true;
                Debug.Log("[RuleManager] 로비 복귀: 클라이언트에게 작전 종료 통지 후 호스트 종료");
                RPC_NotifyStageClosed();
                LeaveSession(LobbyReturnRule.ClampHostLeaveDelay(hostLeaveDelaySeconds));
                break;

            case LobbyReturnAction.LeaveSelf:
                _returnRequested = true;
                Debug.Log("[RuleManager] 로비 복귀: 이 클라이언트만 세션 종료");
                LeaveSession(0f);
                break;

            default:
                Debug.Log($"[RuleManager] 로비 복귀 요청 무시 (결과 {HasDecidedResult}, 이미 나가는 중 {_returnRequested})");
                break;
        }
    }

    /// <summary>호스트 → 모두: 작전이 정상 종료됐다. 클라이언트는 각자 세션을 끝낸다(호스트는 지연 뒤 스스로).</summary>
    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void RPC_NotifyStageClosed()
    {
        if (!LobbyReturnRule.ShouldLeaveOnHostNotice(_returnRequested, Object.HasStateAuthority))
        {
            return;
        }

        _returnRequested = true;
        Debug.Log("[RuleManager] 호스트의 작전 종료 통지 — 세션 종료");
        LeaveSession(0f);
    }

    private static void LeaveSession(float delaySeconds)
    {
        NetworkManager network = NetworkManager.Instance;

        if (network == null)
        {
            Debug.LogError("[RuleManager] NetworkManager가 없어 로비로 돌아갈 수 없습니다.");
            return;
        }

        network.LeaveSessionAfterDelay(delaySeconds, StageEndedMessage);
    }

    private void ConsumeStageResult()
    {
        _consumedResult = ReadResult();
        _hasConsumedResult = true;

        Debug.Log($"[RuleManager] 스테이지 결과 반영: {_consumedResult}");

        GameManager gameManager = GameManager.Instance;

        if (gameManager == null)
        {
            Debug.LogError("[RuleManager] GameManager.Instance가 없습니다.");
        }
        else if (_consumedResult.IsSuccess)
        {
            gameManager.EscapeSuccess(_consumedResult);
        }
        else
        {
            gameManager.MissionFailed(_consumedResult);
        }

        StageResultReady?.Invoke(_consumedResult);
    }

    /// <summary>상태 권한만. 결과의 모든 칸을 같은 틱에 쓴다(default 면 결과 없음으로 초기화).</summary>
    private void WriteResult(in StageResultSnapshot result)
    {
        if (!Object.HasStateAuthority)
        {
            return;
        }

        result.PackRowsTo(_packedRows);

        for (int i = 0; i < _packedRows.Length; i++)
        {
            ResultRows.Set(i, _packedRows[i]);
        }

        ResultBaseTotal = result.BaseTotal;
        ResultFinalTotal = result.FinalTotal;
        ResultBonusApplied = result.BonusApplied;
        ResultRowCount = result.RowCount;
        ResultSpawnedPlayers = result.SpawnedPlayers;
        ResultAlivePlayers = result.AlivePlayers;
        ResultOutcomeRaw = (int)result.Outcome;
    }

    private StageResultSnapshot ReadResult()
    {
        for (int i = 0; i < _packedRows.Length; i++)
        {
            _packedRows[i] = ResultRows[i];
        }

        return StageResultSnapshot.FromPacked(
            ResultOutcomeRaw,
            ResultBaseTotal,
            ResultFinalTotal,
            ResultBonusApplied,
            ResultSpawnedPlayers,
            ResultAlivePlayers,
            ResultRowCount,
            _packedRows);
    }

    /// <summary>지금 세션에 스폰된 플레이어 아바타(나간 사람은 Despawn 으로 목록에서 빠진다)와 생존자 수.</summary>
    private static StageHeadcount CountPlayers()
    {
        var headcount = new StageHeadcount();
        List<PlayerData> players = PlayerData.ActivePlayers;

        for (int i = 0; i < players.Count; i++)
        {
            PlayerData player = players[i];

            if (player != null && player.Object != null && player.Object.IsValid)
            {
                headcount.Add(player.IsDead);
            }
        }

        return headcount;
    }

    /// <summary>상태 권한만. 출발 승인 순간의 정산: 생존자 가방 + 본부 구역 바닥 아이템(줍지 않은 것).</summary>
    private StageResultSnapshot BuildSuccessResult()
    {
        StageHeadcount headcount = CountPlayers();
        _settlementItems.Clear();

        ItemDatabase database = ItemDatabase.Instance;

        if (database == null)
        {
            Debug.LogError("[RuleManager] ItemDatabase가 없어 전리품 가치를 정산하지 못했습니다. 정산 0으로 처리합니다.");
        }
        else
        {
            CollectSurvivorBags(database);
            CollectHeadquartersFloorItems(database);
        }

        StageOutcome outcome = StageOutcomeRule.Evaluate(StageOutcome.None, true, headcount.Spawned, headcount.Alive);
        StageSettlement settlement = StageSettlement.Calculate(_settlementItems, headcount.Spawned, headcount.Alive, StageResultSnapshot.MaxRows);
        var rows = new StageResultRow[settlement.RowCount];

        for (int i = 0; i < rows.Length; i++)
        {
            SettlementRow row = settlement.GetRow(i);
            rows[i] = new StageResultRow(row.IsRest ? StageResultRow.RestItemId : row.ItemId, row.Count, row.Value);
        }

        return new StageResultSnapshot(
            (StageResultOutcome)(int)outcome,
            settlement.BaseTotal,
            settlement.FinalTotal,
            settlement.BonusApplied,
            headcount.Spawned,
            headcount.Alive,
            rows,
            rows.Length);
    }

    private void CollectSurvivorBags(ItemDatabase database)
    {
        List<PlayerData> players = PlayerData.ActivePlayers;

        for (int i = 0; i < players.Count; i++)
        {
            PlayerData player = players[i];

            if (player == null || player.Object == null || !player.Object.IsValid || player.IsDead)
            {
                continue;
            }

            InventoryManager inventory = player.GetComponent<InventoryManager>();

            if (inventory == null || inventory.Object == null || !inventory.Object.IsValid)
            {
                continue;
            }

            for (int slot = 0; slot < InventoryManager.MaxSlotCount; slot++)
            {
                AddSettlementItem(database, inventory.Slots[slot]);
            }
        }
    }

    private void CollectHeadquartersFloorItems(ItemDatabase database)
    {
        if (headquartersZone == null)
        {
            return;
        }

        // 출발 승인 때 한 번만 부른다(매 프레임 아님).
        NetworkItem[] items = FindObjectsByType<NetworkItem>(FindObjectsSortMode.None);

        for (int i = 0; i < items.Length; i++)
        {
            NetworkItem item = items[i];

            if (item == null || item.Object == null || !item.Object.IsValid || item.IsPickedUp)
            {
                continue;
            }

            if (headquartersZone.ContainsPoint(item.transform.position))
            {
                AddSettlementItem(database, item.ItemId);
            }
        }
    }

    private void AddSettlementItem(ItemDatabase database, int itemId)
    {
        if (itemId == InventoryManager.EmptySlot)
        {
            return;
        }

        ItemData data = database.GetItemData(itemId);

        if (data == null)
        {
            return;
        }

        bool isLoot = StageLootRule.IsLoot(data.itemType == ItemType.stealable, itemId, exitItemId);
        _settlementItems.Add(new SettlementItem(itemId, data.sellPrice, isLoot));
    }

    /// <summary>
    /// 새 라운드 시작 시 탈출 규칙 초기화
    /// </summary>
    public void ResetEscapeRule()
    {
        if (!Object.HasStateAuthority)
        {
            return;
        }

        IsDepartureStarted = false;
        IsLevelCleared = false;
        _cooldown?.Clear();

        Debug.Log("[RuleManager] 탈출 규칙 초기화");
    }
}
