using System.Collections.Generic;
using Fusion;
using Pawntom.Enemy.Authoring;
using Pawntom.Network;
using UnityEngine;

/// <summary>
/// SprinklerZone
///
/// 담당:
/// - 실제 맵의 스프링클러 효과 구역 관리
/// - 해킹 성공 시 스프링클러를 일정 시간 작동(GAME_DESIGN §3.4: 5초)
/// - 작동 중 구역 안의 플레이어·적에게 감속 효과 적용, 구역을 벗어난 대상에게도 일정 시간 감속 유지
///   (플레이어: <see cref="PlayerController.ApplySprinklerSlow"/>, 적: <see cref="EnemyAgent.SpeedMultiplier"/>)
/// - 작동 중 구역 안의 털공 흔적 정화(영역 내 털공 전부 파괴)
/// - 한 번 사용한 스프링클러는 재사용 불가
///
/// 네트워크:
/// - 사용됨·작동 중·작동 타이머는 [Networked] — 상태 권한(호스트)만 쓴다. 늦게 들어온 참가자도 같은 상태를 받는다.
/// - <see cref="ActivateSprinkler"/> 는 "요청"이다. 클라이언트는 RPC 로 보내고, 상태 권한이 요청자의 생존·단말기 위치·
///   구역 발견·1회용 여부·쿨다운을 다시 판정한다(<see cref="SprinklerRule"/>). 거부되면 요청자에게만 알린다.
/// - 감속·흔적 정화는 상태 권한의 FixedUpdateNetwork 에서만 한다. 물리 트리거 이벤트는 쓰지 않는다(재시뮬레이션 중복 방지) —
///   대상 목록(<see cref="PlayerData.ActivePlayers"/>, <see cref="EnemyAgent.Active"/>, <see cref="FurBallTrace.Active"/>)의 위치를 박스 안인지로 본다.
/// - 이 박스(BoxCollider)가 곧 "방" 범위다 — 본부 지도의 점 버튼 위치·5초 작동 구역 표시도 이 박스로 그린다(TerminalRoomDeviceLayer).
/// - 소음(적 어그로): 가동 순간 반경 <see cref="lureRadius"/> 안의 적을 이 방으로 부른다(하울링 소집과 같은 경로 — 추격 중인 적은 무시).
///   상태 권한에서 <see cref="AuthorityActivated"/> 도 1회 발행한다.
/// - 작동 연출(<see cref="activeEffect"/>)은 상태 변경 감지와 Spawned 에서 모든 피어가 반영한다.
///
/// 주의:
/// - 구역 발견 여부는 이 스크립트가 관리하지 않음 — DiscoverableArea 가 담당
///
/// 사용 위치:
/// - Sprinkler_01 > SprinklerTrigger 오브젝트에 붙임 (같은 오브젝트에 NetworkObject 필요)
///
/// 필요 컴포넌트:
/// - BoxCollider
/// - Is Trigger ON
/// </summary>
[RequireComponent(typeof(BoxCollider))]
public class SprinklerZone : NetworkBehaviour
{
    [Header("State (세션 없는 미리보기용 — 세션 중 실제 값은 상태 권한이 동기화)")]
    [SerializeField] private bool isUsed;
    [SerializeField] private bool isRunning;

    [Header("Sprinkler Option")]
    [SerializeField] private float activeDuration = 5f;
    [Tooltip("구역 안 이동 속도 배율(소폭 감속). 1 = 그대로")]
    [SerializeField, Range(0.1f, 1f)] private float slowMultiplier = 0.75f;
    [SerializeField] private float afterExitSlowDuration = 3f;

    [Tooltip("가동 순간 이 반경(m) 안의 적을 이 방으로 부른다(소음). 0 이면 부르지 않는다")]
    [SerializeField, Min(0f)] private float lureRadius = 20f;

    [Tooltip("작동 중 구역 안 털공 흔적을 없앤다(GAME_DESIGN §3.4 흔적 정화)")]
    [SerializeField] private bool purgeFurTraces = true;

    [Header("Rule")]
    [Tooltip("이 스프링클러가 속한 구역. 연결하면 상태 권한이 '발견된 구역인지'도 검증한다. 비우면 검사하지 않음")]
    [SerializeField] private DiscoverableArea area;

    [Header("Room Shape")]
    [Tooltip("켜면 BoxCollider 안에서 벽·문으로 막힌 방 모양만 효과 범위로 쓴다(복도 제외). 박스는 방보다 넉넉하게만 잡으면 된다")]
    [SerializeField] private bool fitToWalls = true;

    [Header("Optional Visual")]
    [Tooltip("작동 중에만 켤 오브젝트(천장 파티클 등). 비우면 무시")]
    [SerializeField] private GameObject activeEffect;

    [Networked, OnChangedRender(nameof(OnSprinklerStateChanged))]
    private NetworkBool NetUsed { get; set; }

    [Networked, OnChangedRender(nameof(OnSprinklerStateChanged))]
    private NetworkBool NetRunning { get; set; }

    [Networked] private TickTimer RunTimer { get; set; }

    /// <summary>상태가 이 피어에 반영될 때(원격 포함).</summary>
    public event System.Action<SprinklerZone> StateChanged;

    /// <summary>내(이 피어의) 가동 요청이 상태 권한에서 거부됐다.</summary>
    public static event System.Action<SprinklerZone, RequestVerdict> LocalRequestRejected;

    /// <summary>상태 권한에서만, 가동이 확정된 순간 1회. 소음 이벤트(적 Investigate 유도) 연결 지점. 인자 = 필드 중심.</summary>
    public static event System.Action<SprinklerZone, Vector3> AuthorityActivated;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        LocalRequestRejected = null;
        AuthorityActivated = null;
        TraceBuffer.Clear();
        EnemySlowHolders.Clear();
        EnemyBuffer.Clear();
    }

    // 디스폰이 목록을 바꾸므로 먼저 복사한다(사전 할당, 매 틱 new 없음).
    private static readonly List<FurBallTrace> TraceBuffer = new List<FurBallTrace>(64);

    private BoxCollider _zoneCollider;
    private RequestCooldown _cooldown;

    // 상태 권한에서만: 이 스프링클러가 감속 중인 적과 감속이 끝나는 시각. 여러 스프링클러가 같은 적을 동시에 느리게 할 수 있어
    // 몇 곳이 잡고 있는지(EnemySlowHolders)를 세고, 마지막 하나가 놓을 때 원래 속도로 되돌린다.
    private readonly Dictionary<EnemyAgent, TickTimer> _slowedEnemies = new Dictionary<EnemyAgent, TickTimer>(4);
    private static readonly Dictionary<EnemyAgent, int> EnemySlowHolders = new Dictionary<EnemyAgent, int>(8);
    private static readonly List<EnemyAgent> EnemyBuffer = new List<EnemyAgent>(8);

    private RoomShape _shape;
    private bool _shapeBuilt;

    /// <summary>벽으로 잘라 낸 방 모양(처음 쓸 때 한 번 계산). 꺼져 있거나 못 찾으면 null — 그때는 박스를 그대로 쓴다.</summary>
    public RoomShape Shape
    {
        get
        {
            if (!_shapeBuilt)
            {
                _shapeBuilt = true;
                _shape = BuildShape();

                if (_shape != null && _shape.Leaked)
                {
                    Debug.LogWarning($"[SprinklerZone] {name}: 방이 벽·문으로 다 막혀 있지 않아 BoxCollider 범위에서 잘랐습니다. " +
                                     "박스가 방보다 작거나 문 없는 통로가 있는지 확인하세요.", this);
                }
            }

            return _shape;
        }
    }

    private RoomShape BuildShape()
    {
        BoxCollider box = _zoneCollider != null ? _zoneCollider : GetComponent<BoxCollider>();
        return fitToWalls && box != null ? RoomShape.Build(transform.position, RoomShape.WorldBounds(box)) : null;
    }

    /// <summary>이 스프링클러가 덮는 방 범위(월드). 본부 지도 표시용.</summary>
    public Bounds RoomBounds => Shape != null ? Shape.Bounds
        : _zoneCollider != null ? _zoneCollider.bounds : new Bounds(transform.position, Vector3.one);

    /// <summary>이 스프링클러가 속한 구역(미해금이면 조작 불가). 비어 있으면 검사하지 않는다.</summary>
    public DiscoverableArea Area => area;

    private bool IsNetworkReady => Object != null && Object.IsValid;

    public bool IsUsed => IsNetworkReady ? (bool)NetUsed : isUsed;
    public bool IsRunning => IsNetworkReady ? (bool)NetRunning : isRunning;

    private void Awake()
    {
        _zoneCollider = GetComponent<BoxCollider>();
        _zoneCollider.isTrigger = true;
        ApplyVisual();
    }

    public override void Spawned()
    {
        _cooldown = new RequestCooldown(HostRequesters.SecondsToTicks(Runner, HostRequesters.DefaultCooldownSeconds));

        if (Object.HasStateAuthority)
        {
            NetUsed = isUsed;
            NetRunning = false;
            RunTimer = TickTimer.None;
        }

        ApplyVisual();
        PrepareShape(null);
        StateChanged?.Invoke(this);
    }

    /// <summary>
    /// 방 모양을 미리 계산해 둔다. 가동 순간에 계산하면 그 프레임이 끊긴다.
    /// 본부가 아직 도킹 자리로 옮겨지지 않았으면(벽 위치가 바뀐다) 옮겨진 뒤에 한다.
    /// </summary>
    private void PrepareShape(StageNetworkState stage)
    {
        StageNetworkState.PlanReady -= PrepareShape;

        if (stage == null && StageNetworkState.ResolveSpawnMode(out _) == Pawntom.Stage.StageSpawnMode.Wait)
        {
            StageNetworkState.PlanReady += PrepareShape;
            return;
        }

        _ = Shape;
    }

    private void OnDestroy()
    {
        StageNetworkState.PlanReady -= PrepareShape;
    }

    public override void Despawned(NetworkRunner runner, bool hasState)
    {
        StageNetworkState.PlanReady -= PrepareShape;
        _cooldown?.Clear();
        ReleaseEnemies(true);
    }

    // ───────── 요청 ─────────

    /// <summary>
    /// 해킹 성공 후 스프링클러 작동을 요청. 한 번 작동한 스프링클러는 다시 작동할 수 없음.
    /// 결과는 <see cref="IsUsed"/>/<see cref="IsRunning"/> 변화로 확인한다(호출 직후 가정하지 않는다).
    /// </summary>
    public void ActivateSprinkler()
    {
        if (!IsNetworkReady)
        {
            Debug.LogWarning($"[SprinklerZone] {gameObject.name} 가 네트워크에 스폰되지 않아 작동할 수 없습니다(NetworkObject 확인).", this);
            return;
        }

        if (Object.HasStateAuthority)
        {
            HandleActivate(Runner.LocalPlayer);
        }
        else
        {
            RPC_RequestActivate();
        }
    }

    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    private void RPC_RequestActivate(RpcInfo info = default)
    {
        HandleActivate(info.Source);
    }

    // ───────── 상태 권한 ─────────

    private void HandleActivate(PlayerRef source)
    {
        if (!Object.HasStateAuthority)
        {
            return;
        }

        int tick = Runner.Tick.Raw;
        RequesterFacts requester = HostRequesters.ForTerminal(source, _cooldown, tick);
        bool discovered = area == null || area.IsDiscovered;
        RequestVerdict verdict = SprinklerRule.Evaluate(NetUsed, discovered, requester);

        if (verdict != RequestVerdict.Accepted)
        {
            Reject(source, verdict);
            return;
        }

        _cooldown.Record(HostRequesters.Key(source), tick);

        NetUsed = true;
        NetRunning = true;
        RunTimer = TickTimer.CreateFromSeconds(Runner, Mathf.Max(0.1f, activeDuration));

        Debug.Log($"[SprinklerZone] 스프링클러 작동 시작: {gameObject.name}");

        // 가동 즉시 한 번: 안의 대상 감속·흔적 정화, 소음 이벤트.
        TickEffectsOnAuthority();
        LureNearbyEnemies();
        AuthorityActivated?.Invoke(this, NoisePoint);
    }

    /// <summary>소음이 나는 지점 = 방 안의 대표 지점(바닥 높이). 방 모양이 없으면 박스 가운데 바닥.</summary>
    private Vector3 NoisePoint
    {
        get
        {
            if (Shape != null)
            {
                return Shape.Anchor;
            }

            Bounds box = _zoneCollider.bounds;
            return new Vector3(box.center.x, box.min.y, box.center.z);
        }
    }

    // 상태 권한에서만: 반경 안의 적에게 "이 방을 조사하라"고 알린다. 실제로 갈지(추격 중이면 무시 등)는 적의 두뇌가 정한다.
    private void LureNearbyEnemies()
    {
        if (lureRadius <= 0f)
        {
            return;
        }

        IReadOnlyList<EnemyAgent> enemies = EnemyAgent.Active;

        if (enemies == null || enemies.Count == 0)
        {
            return;
        }

        Vector3 noise = NoisePoint;
        float sqrRadius = lureRadius * lureRadius;
        int lured = 0;

        for (int i = 0; i < enemies.Count; i++)
        {
            EnemyAgent enemy = enemies[i];

            if (enemy == null || (enemy.transform.position - noise).sqrMagnitude > sqrRadius)
            {
                continue;
            }

            enemy.Lure(noise);
            lured++;
        }

        if (lured > 0)
        {
            Debug.Log($"[SprinklerZone] {gameObject.name} 소음으로 적 {lured}명을 불렀습니다.");
        }
    }

    public override void FixedUpdateNetwork()
    {
        if (!Object.HasStateAuthority)
        {
            return;
        }

        // 작동이 끝난 뒤에도 구역을 벗어난 적의 남은 감속 시간을 지켜보다가 풀어 준다.
        ReleaseEnemies(false);

        if (!NetRunning)
        {
            return;
        }

        if (RunTimer.ExpiredOrNotRunning(Runner))
        {
            RunTimer = TickTimer.None;
            NetRunning = false;
            Debug.Log($"[SprinklerZone] 스프링클러 작동 종료: {gameObject.name}");
            return;
        }

        if (Runner.IsForward)
        {
            TickEffectsOnAuthority();
        }
    }

    // 작동 중 매 틱: 구역 안 대상의 감속 시간을 계속 갱신한다 → 벗어나면 afterExitSlowDuration 동안 유지(예전 Stay/Exit 동작과 같다).
    private void TickEffectsOnAuthority()
    {
        // 플레이어: 남은 감속 시간을 플레이어의 네트워크 상태에 적는다(예측하는 클라이언트도 같은 속도).
        List<PlayerData> players = PlayerData.ActivePlayers;

        for (int i = 0; i < players.Count; i++)
        {
            PlayerData player = players[i];

            if (player == null || !Contains(player.transform.position))
            {
                continue;
            }

            PlayerController controller = player.Controller;

            if (controller != null)
            {
                controller.ApplySprinklerSlow(slowMultiplier, afterExitSlowDuration);
            }
        }

        // 적: 호스트에서만 움직이므로 여기서 속도 배율을 바꾼다.
        IReadOnlyList<EnemyAgent> enemies = EnemyAgent.Active;

        for (int i = 0; i < enemies.Count; i++)
        {
            EnemyAgent enemy = enemies[i];

            if (enemy != null && Contains(enemy.transform.position))
            {
                SlowEnemy(enemy);
            }
        }

        if (purgeFurTraces)
        {
            PurgeFurTraces();
        }
    }

    private void SlowEnemy(EnemyAgent enemy)
    {
        if (!_slowedEnemies.ContainsKey(enemy))
        {
            int holders;
            EnemySlowHolders.TryGetValue(enemy, out holders);
            EnemySlowHolders[enemy] = holders + 1;
            enemy.SpeedMultiplier = slowMultiplier;
        }

        _slowedEnemies[enemy] = TickTimer.CreateFromSeconds(Runner, Mathf.Max(0f, afterExitSlowDuration));
    }

    // 감속 시간이 끝난(또는 all 이면 전부) 적을 놓아 준다. 이 적을 잡고 있는 스프링클러가 더 없으면 원래 속도로.
    private void ReleaseEnemies(bool all)
    {
        if (_slowedEnemies.Count == 0)
        {
            return;
        }

        EnemyBuffer.Clear();

        foreach (KeyValuePair<EnemyAgent, TickTimer> pair in _slowedEnemies)
        {
            if (all || pair.Key == null || Runner == null || pair.Value.ExpiredOrNotRunning(Runner))
            {
                EnemyBuffer.Add(pair.Key);
            }
        }

        for (int i = 0; i < EnemyBuffer.Count; i++)
        {
            EnemyAgent enemy = EnemyBuffer[i];
            _slowedEnemies.Remove(enemy);

            if (enemy == null)
            {
                // 파괴된 적은 되돌릴 속도가 없다. 정적 목록에 남은 항목만 치운다.
                EnemySlowHolders.Remove(enemy);
                continue;
            }

            int holders;
            EnemySlowHolders.TryGetValue(enemy, out holders);
            holders--;

            if (holders <= 0)
            {
                EnemySlowHolders.Remove(enemy);
                enemy.SpeedMultiplier = 1f;
            }
            else
            {
                EnemySlowHolders[enemy] = holders;
            }
        }

        EnemyBuffer.Clear();
    }

    private void PurgeFurTraces()
    {
        IReadOnlyList<FurBallTrace> traces = FurBallTrace.Active;

        if (traces == null || traces.Count == 0)
        {
            return;
        }

        TraceBuffer.Clear();

        for (int i = 0; i < traces.Count; i++)
        {
            FurBallTrace trace = traces[i];

            if (trace == null || trace.Object == null || !trace.Object.IsValid)
            {
                continue;
            }

            Vector3 position = trace.transform.position;

            if (Contains(position))
            {
                TraceBuffer.Add(trace);
            }
        }

        for (int i = 0; i < TraceBuffer.Count; i++)
        {
            Runner.Despawn(TraceBuffer[i].Object);
        }

        TraceBuffer.Clear();
    }

    private bool Contains(Vector3 point)
    {
        if (_zoneCollider == null || !_zoneCollider.enabled)
        {
            return false;
        }

        if (Shape != null)
        {
            return Shape.Contains(point);
        }

        // 발 위치가 박스 바닥 경계에 걸칠 수 있어 조금 올려서 본다.
        Vector3 probe = point + Vector3.up * 0.1f;
        return (_zoneCollider.ClosestPoint(probe) - probe).sqrMagnitude < 0.0001f;
    }

#if UNITY_EDITOR
    private RoomShape _gizmoShape;
    private double _gizmoBuiltAt = -10d;

    // 씬에서 선택하면 효과 범위(방 모양)를 보라색으로 보여 준다. 박스 크기를 맞출 때 확인용.
    private void OnDrawGizmosSelected()
    {
        if (Application.isPlaying)
        {
            Shape?.DrawGizmos(new Color(0.62f, 0.42f, 1f, 0.45f));
            return;
        }

        if (UnityEditor.EditorApplication.timeSinceStartup - _gizmoBuiltAt > 0.5d)
        {
            _gizmoBuiltAt = UnityEditor.EditorApplication.timeSinceStartup;
            _gizmoShape = BuildShape();
        }

        _gizmoShape?.DrawGizmos(new Color(0.62f, 0.42f, 1f, 0.45f));
    }
#endif

    private void Reject(PlayerRef source, RequestVerdict verdict)
    {
        Debug.Log($"[SprinklerZone] {gameObject.name} 가동 요청 거부: {verdict}");

        if (source == Runner.LocalPlayer)
        {
            LocalRequestRejected?.Invoke(this, verdict);
        }
        else if (source != PlayerRef.None)
        {
            RPC_NotifyRejected(source, (int)verdict);
        }
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void RPC_NotifyRejected([RpcTarget] PlayerRef target, int verdict)
    {
        Debug.Log($"[SprinklerZone] {gameObject.name} 내 가동 요청 거부됨: {(RequestVerdict)verdict}");
        LocalRequestRejected?.Invoke(this, (RequestVerdict)verdict);
    }

    // ───────── 보여주기 (모든 피어) ─────────

    private void OnSprinklerStateChanged()
    {
        ApplyVisual();
        StateChanged?.Invoke(this);
    }

    private void ApplyVisual()
    {
        if (activeEffect != null)
        {
            activeEffect.SetActive(IsRunning);
        }
    }

    [ContextMenu("TEST Activate")]
    private void TestActivate()
    {
        ActivateSprinkler();
    }
}