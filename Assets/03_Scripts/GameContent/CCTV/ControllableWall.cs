using Fusion;
using Pawntom.Enemy.Adapters;
using Pawntom.Enemy.Core;
using Pawntom.Network;
using Pawntom.Stage;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// ControllableWall
///
/// 담당:
/// - 실제 맵에 있는 격벽의 해금 상태 관리
/// - 실제 격벽 열림/닫힘 처리
/// - 열린 상태에서는 실제 벽 Renderer/Collider를 끔
/// - 닫힌 상태에서는 실제 벽 Renderer/Collider를 켬
/// - 같은 오브젝트에 <see cref="SlidingDoorView"/> 가 있으면 Renderer 를 끄는 대신 문짝을 양쪽으로 열고 닫는다(Collider 는 똑같이 바로 바뀐다)
/// - CCTV/미니맵용 격벽 표시만 빨강/파랑으로 변경
///
/// 특징:
/// - 상태(IsUnlocked/IsOpen)는 [Networked] 값으로 StateAuthority가 권위를 가진다
/// - 공개 조작 메서드(Unlock/TryFieldOpen/OpenWall/CloseWall/ToggleWall)는 "요청"이다. 클라이언트는 RPC 로 보내고,
///   상태 권한이 요청자(RpcInfo.Source)를 다시 판정한다(<see cref="WallCommandRule"/>):
///   생존, 위치(현장 개방 = 문 근처 / 본부 조작 = 단말기 앞·본부 안), 상태 전이 유효성, 짧은 쿨다운.
///   거부되면 요청자에게만 <see cref="LocalRequestRejected"/> 로 알린다. 호출 직후 상태가 바뀌었다고 가정하지 않는다.
/// - 초기 해금 상태: 상태 권한이 Spawned 에서 레벨 데이터(StageLayoutProvider) → 같은 오브젝트의 DoorLayoutMarker →
///   기본값(잠김) 순으로 정한다.
/// - 연출 세션(튜토리얼)의 체크포인트 복원(<see cref="RestoreCheckpointState"/>)은 검증 없이 상태 권한에서 바로 쓴다.
///
/// 사용 위치:
/// - 실제 맵의 Wall_01, Wall_02 같은 격벽 오브젝트에 붙임
/// </summary>
public class ControllableWall : NetworkBehaviour, IEnemyDoorway
{
    [Header("Actual Wall")]
    [Tooltip("실제 맵에서 보이는 벽 Renderer")]
    [SerializeField] private Renderer[] actualWallRenderers;

    [Tooltip("실제 플레이어를 막는 Collider")]
    [SerializeField] private Collider[] actualWallColliders;

    [Header("Navigation")]
    [Tooltip("닫힘 상태에서만 켜지는 NavMeshObstacle(Carve). 비워 두면 자기/자식에서 자동 탐색한다. " +
             "이 격벽은 NavMesh 굽기에서 제외(NavMeshModifier의 Ignore From Build)해야 열렸을 때 적이 지나간다")]
    [SerializeField] private NavMeshObstacle navMeshObstacle;

    [Header("Minimap / CCTV Visual")]
    [Tooltip("CCTV/미니맵에 보이는 격벽 표시용 Renderer")]
    [SerializeField] private Renderer minimapWallRenderer;

    // 세 상태를 색(빨강·파랑·초록)과 모양(꽉 찬 막대 / 얇은 막대 / 자물쇠)으로 이중 구분한다.
    // 해금 안 된 격벽은 열 수 없으므로 실제 상태는 이 셋뿐이다(UI_SPEC 3.2 참고).
    [Header("Minimap Colors")]
    [Tooltip("잠김(해금 안 됨, 닫힘) = 코랄 #FF4E56")]
    [SerializeField] private Color minimapClosedColor = new Color(1f, 0.306f, 0.337f, 1f);

    [Tooltip("열림 = 민트 #10FFB8. 막대가 얇아져 통로가 뚫린 모양으로 보인다")]
    [SerializeField] private Color minimapOpenColor = new Color(0.063f, 1f, 0.722f, 1f);

    [Tooltip("해금됐지만 닫혀 있을 때 = 파랑 #2F8CFF (대본의 \"푸른색이 됐습니다\")")]
    [SerializeField] private Color minimapUnlockedColor = new Color(0.184f, 0.549f, 1f, 1f);

    [Header("Minimap Shape")]
    [Tooltip("열림일 때 표시용 막대의 두께 비율. 작을수록 가늘다. 1이면 두께 변화 없음")]
    [SerializeField, Range(0.1f, 1f)] private float openThicknessRatio = 0.3f;

    [Tooltip("미니맵 격벽 막대를 둥근 알약 모양으로 그린다. 끄면 예전 각진 막대")]
    [SerializeField] private bool roundedMinimapShape = true;

    [Tooltip("잠김일 때 격벽 위에 띄울 자물쇠 아이콘(위에서 본 모양). 비우면 표시하지 않는다")]
    [SerializeField] private Sprite lockIcon;

    [Tooltip("자물쇠 아이콘의 월드 크기(m)")]
    [SerializeField, Min(0.2f)] private float lockIconSize = 1.4f;

    // 월드(3D)에서도 육안으로 상태를 구분할 수 있게 한다. 실제 벽은 열리면 사라지므로 표시는 벽과 따로 둔다.
    [Header("World Indicator (현장 육안 구분)")]
    [Tooltip("바닥 문턱 띠에 쓰는 단색 재질(URP Unlit). 비우면 띠는 만들지 않고 벽 틴트만 적용한다")]
    [SerializeField] private Material indicatorMaterial;

    [Tooltip("닫힌 실제 벽에 상태색을 섞는 비율. 0 이면 벽 색은 그대로")]
    [SerializeField, Range(0f, 0.8f)] private float worldTintStrength = 0.35f;

    [Header("Field Open (현장 상호작용)")]
    [Tooltip("끄면 현장에서 상호작용 키로 격벽을 열 수 없다. 본부(OpenWall/CloseWall)에서만 열고 닫으며, 한 번 열린 격벽은 본부에서 닫기 전까지 열려 있다")]
    [SerializeField] private bool allowFieldOpen = true;


    [Tooltip("현장에서 상호작용 키로 연 뒤 자동으로 닫힐 때까지의 시간. GAME_DESIGN 격벽: Open → 5초 후 Unlocked 회귀")]
    [SerializeField, Min(0.5f)] private float fieldOpenSeconds = 5f;

    [Tooltip("닫힐 차례에 문 자리에 플레이어가 있으면 이만큼 미룬다(끼임 방지)")]
    [SerializeField, Min(0.1f)] private float closeRetrySeconds = 0.5f;

    [Header("Breach (브루투스)")]
    [Tooltip("브루투스가 몇 번 들이받으면 부서지는가. GAME_DESIGN §3.3: 3초간 3회 충돌")]
    [SerializeField, Range(1, 10)] private int breachDurability = 3;

    [Tooltip("브루투스가 순찰하며 연 문이 다시 닫히기까지의 시간. 지나가는 동안에는 닫히지 않는다")]
    [SerializeField, Min(0.5f)] private float enemyOpenSeconds = 2.5f;

    [Networked, OnChangedRender(nameof(OnWallStateChanged))]
    public NetworkBool IsUnlocked { get; private set; }

    [Networked, OnChangedRender(nameof(OnWallStateChanged))]
    public NetworkBool IsOpen { get; private set; }

    /// <summary>현장에서 연 경우 자동으로 닫힐 시각. 본부에서 연 경우(수동)는 None.</summary>
    [Networked] private TickTimer AutoCloseTimer { get; set; }

    /// <summary>브루투스에게 들이받힌 횟수. 추격이 끊겨도 남는다 — 두 번 맞은 문은 다음에 한 번이면 부서진다.</summary>
    [Networked, OnChangedRender(nameof(OnBreachChanged))]
    public byte BreachHits { get; private set; }

    /// <summary>
    /// 부서졌다(GAME_DESIGN §3.4 Destroyed). 영구 개방이고 본부도 현장도 다시 조작할 수 없다.
    /// 부서질 때 <see cref="IsOpen"/> 도 함께 켜지므로, 열렸는지만 보는 쪽은 고칠 것이 없다.
    /// </summary>
    [Networked, OnChangedRender(nameof(OnBreachChanged))]
    public NetworkBool IsBroken { get; private set; }

    /// <summary>상태가 바뀔 때마다(원격 포함) 호출된다. UI가 구독해 새로고침한다.</summary>
    public event System.Action OnStateChanged;

    /// <summary>내(이 피어의) 요청이 상태 권한에서 거부됐다. 요청한 피어에서만 발생한다.</summary>
    public static event System.Action<ControllableWall, WallCommand, RequestVerdict> LocalRequestRejected;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        LocalRequestRejected = null;
    }

    private RequestCooldown _cooldown;

    // 문짝을 미끄러뜨리는 연출. 없으면(튜토리얼의 예전 문) 벽이 켜지고 꺼지기만 한다.
    private SlidingDoorView _slidingDoor;

    // 브루투스에게 맞아 휘고 부서지는 모습. 없으면(튜토리얼의 예전 문) 부서질 때 문짝이 사라지기만 한다.
    private DoorBreakView _breakView;
    private bool _spawnedView;

    // 닫혀 있을 때의 문 자리(콜라이더 경계). 열리면 콜라이더가 꺼지므로 미리 잡아 둔다.
    private Bounds _doorwayBounds;
    private bool _hasDoorwayBounds;

    private void Awake()
    {
        _slidingDoor = GetComponent<SlidingDoorView>();
        _breakView = GetComponent<DoorBreakView>();

        // Inspector에 직접 연결하지 않았을 때를 위한 자동 탐색
        if (actualWallRenderers == null || actualWallRenderers.Length == 0)
        {
            actualWallRenderers = GetComponentsInChildren<Renderer>();
        }

        if (actualWallColliders == null || actualWallColliders.Length == 0)
        {
            actualWallColliders = GetComponentsInChildren<Collider>();
        }

        if (navMeshObstacle == null)
        {
            navMeshObstacle = GetComponentInChildren<NavMeshObstacle>();
        }

        CacheDoorwayBounds();
        CacheLeafBounds();
    }

    private void CacheDoorwayBounds()
    {
        if (actualWallColliders == null)
        {
            return;
        }

        for (int i = 0; i < actualWallColliders.Length; i++)
        {
            Collider wallCollider = actualWallColliders[i];

            if (wallCollider == null || !wallCollider.enabled || wallCollider.isTrigger)
            {
                continue;
            }

            if (!_hasDoorwayBounds)
            {
                _doorwayBounds = wallCollider.bounds;
                _hasDoorwayBounds = true;
            }
            else
            {
                _doorwayBounds.Encapsulate(wallCollider.bounds);
            }
        }

        // 문 앞뒤로 서 있는 플레이어도 "문 자리"로 본다.
        _doorwayBounds.Expand(0.6f);
    }

    /// <summary>
    /// 현장에서 E 를 눌렀을 때 열 수 있는 상태면 안내에 띄울 이름, 아니면 null.
    /// 현장 개방이 꺼져 있거나, 잠겼거나, 이미 열려 있으면 안내를 띄우지 않는다.
    /// </summary>
    public string FieldInteractName
    {
        get
        {
            if (!allowFieldOpen || Object == null || !Object.IsValid || !IsUnlocked || IsOpen)
            {
                return null;
            }

            return "격벽 열기";
        }
    }

    private bool IsNetworkReady => Object != null && Object.IsValid;

    /// <summary>
    /// 현장(침투조) 상호작용. 해금된(푸른) 격벽만 열리고, <see cref="fieldOpenSeconds"/> 뒤 자동으로 닫힌다.
    /// 잠긴(붉은) 격벽이면 false — 본부 해킹으로 먼저 해금해야 한다.
    /// true 는 "요청을 보냈다"는 뜻이다. 열림은 상태 권한이 요청자 위치를 확인한 뒤 <see cref="IsOpen"/> 으로 반영된다.
    /// </summary>
    public bool TryFieldOpen()
    {
        if (!IsNetworkReady)
        {
            return false;
        }

        // 로컬에서 미리 걸러도 사유는 호스트 거부와 같은 경로(LocalRequestRejected)로 알린다 — 화면 안내가 한 곳에서 나간다.
        if (!allowFieldOpen)
        {
            LocalRequestRejected?.Invoke(this, WallCommand.FieldOpen, RequestVerdict.Disabled);
            return false;
        }

        if (!IsUnlocked)
        {
            Debug.Log($"[ControllableWall] {gameObject.name} 잠김 — 접근 거부. 본부에서 해킹으로 해금해야 합니다.");
            LocalRequestRejected?.Invoke(this, WallCommand.FieldOpen, RequestVerdict.Locked);
            return false;
        }

        if (IsOpen)
        {
            return false;
        }

        Request(WallCommand.FieldOpen);
        return true;
    }

    // ───────── 요청 → 상태 권한 재검증 ─────────

    private void Request(WallCommand command)
    {
        if (!IsNetworkReady)
        {
            Debug.LogWarning($"[ControllableWall] {gameObject.name} 가 네트워크에 스폰되지 않아 {command} 요청을 보낼 수 없습니다.", this);
            return;
        }

        if (Object.HasStateAuthority)
        {
            HandleRequest(Runner.LocalPlayer, command);
        }
        else
        {
            RPC_Request((int)command);
        }
    }

    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    private void RPC_Request(int command, RpcInfo info = default)
    {
        HandleRequest(info.Source, (WallCommand)command);
    }

    private void HandleRequest(PlayerRef source, WallCommand command)
    {
        if (!Object.HasStateAuthority)
        {
            return;
        }

        int tick = Runner.Tick.Raw;
        RequesterFacts requester = WallCommandRule.IsField(command)
            ? HostRequesters.ForField(source, this, _cooldown, tick)
            : HostRequesters.ForTerminal(source, _cooldown, tick);

        RequestVerdict verdict = WallCommandRule.Evaluate(command, IsUnlocked, IsOpen, allowFieldOpen, requester, IsBroken);

        if (verdict != RequestVerdict.Accepted)
        {
            Reject(source, command, verdict);
            return;
        }

        _cooldown?.Record(HostRequesters.Key(source), tick);

        switch (command)
        {
            case WallCommand.Unlock:
                DoUnlock();
                break;

            case WallCommand.FieldOpen:
                DoFieldOpen();
                break;

            case WallCommand.RemoteOpen:
                DoSetOpen(true);
                break;

            case WallCommand.RemoteClose:
                if (IsDoorwayOccupied())
                {
                    // 문 자리에 누가 있으면 끼이지 않게 기다렸다가, 비는 대로 닫는다(자동 닫힘과 같은 재시도).
                    AutoCloseTimer = TickTimer.CreateFromSeconds(Runner, closeRetrySeconds);
                    break;
                }

                DoSetOpen(false);
                break;
        }
    }

    private void Reject(PlayerRef source, WallCommand command, RequestVerdict verdict)
    {
        Debug.Log($"[ControllableWall] {gameObject.name} {command} 요청 거부: {verdict}");

        if (source == Runner.LocalPlayer)
        {
            LocalRequestRejected?.Invoke(this, command, verdict);
        }
        else if (source != PlayerRef.None)
        {
            RPC_NotifyRejected(source, (int)command, (int)verdict);
        }
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void RPC_NotifyRejected([RpcTarget] PlayerRef target, int command, int verdict)
    {
        Debug.Log($"[ControllableWall] {gameObject.name} 내 요청 거부됨: {(WallCommand)command} / {(RequestVerdict)verdict}");
        LocalRequestRejected?.Invoke(this, (WallCommand)command, (RequestVerdict)verdict);
    }

    private void DoFieldOpen()
    {
        IsOpen = true;
        AutoCloseTimer = TickTimer.CreateFromSeconds(Runner, fieldOpenSeconds);
        Debug.Log($"[ControllableWall] {gameObject.name} 현장 개방 — {fieldOpenSeconds}초 뒤 자동으로 닫힘");
    }

    public override void FixedUpdateNetwork()
    {
        if (!Object.HasStateAuthority || !IsOpen || IsBroken || !AutoCloseTimer.Expired(Runner))
        {
            return;
        }

        if (IsDoorwayOccupied())
        {
            AutoCloseTimer = TickTimer.CreateFromSeconds(Runner, closeRetrySeconds);
            return;
        }

        AutoCloseTimer = TickTimer.None;
        IsOpen = false;
        Debug.Log($"[ControllableWall] {gameObject.name} 자동으로 닫힘(해금 유지)");
    }

    private bool IsDoorwayOccupied()
    {
        if (!_hasDoorwayBounds)
        {
            return false;
        }

        // 죽은 플레이어의 몸은 남아 있어도 자리를 막지 않는다. 막으면 문이 영영 닫히지 않는다.
        for (int i = 0; i < PlayerTarget.AllTargets.Count; i++)
        {
            PlayerTarget target = PlayerTarget.AllTargets[i];

            if (target != null && target.IsVisibleOnMap && _doorwayBounds.Contains(target.transform.position))
            {
                return true;
            }
        }

        // 적이 지나가는 중이면 기다린다. 그 자리에서 닫히면 몸이 문 속에 끼고, 내비 장애물에 갇혀 움직이지 못한다.
        System.Collections.Generic.IReadOnlyList<Pawntom.Enemy.Authoring.EnemyAgent> enemies =
            Pawntom.Enemy.Authoring.EnemyAgent.Active;

        for (int i = 0; i < enemies.Count; i++)
        {
            if (enemies[i] != null && _doorwayBounds.Contains(enemies[i].transform.position))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Fusion에서 NetworkObject가 Spawn된 뒤 호출.
    /// [Networked] 값은 이 시점에야 유효하므로 여기서 초기 상태를 반영한다.
    /// </summary>
    public override void Spawned()
    {
        _cooldown = new RequestCooldown(HostRequesters.SecondsToTicks(Runner, HostRequesters.DefaultCooldownSeconds));

        if (Object.HasStateAuthority)
        {
            ApplyInitialStateFromLevelData();
        }

        EnemyDoorways.Register(this);
        ApplyWallState();
        _spawnedView = true; // 이제부터의 변화는 눈앞에서 일어난 일이다
    }

    public override void Despawned(NetworkRunner runner, bool hasState)
    {
        EnemyDoorways.Unregister(this);
        _cooldown?.Clear();
    }

    // ───────── 브루투스 ─────────

    bool IEnemyDoorway.IsPassable
    {
        get { return !IsNetworkReady || IsOpen || IsBroken; }
    }

    Vector3 IEnemyDoorway.Center
    {
        get { return _doorwayBounds.center; }
    }

    Vector3 IEnemyDoorway.Through
    {
        get
        {
            Transform panel = PanelTransform();
            Vector3 lossy = panel.lossyScale;
            return panel.rotation * (lossy.z >= lossy.x ? Vector3.right : Vector3.forward);
        }
    }

    float IEnemyDoorway.HalfWidth
    {
        get
        {
            Vector3 lossy = PanelTransform().lossyScale;
            return Mathf.Max(lossy.x, lossy.z) * 0.5f;
        }
    }

    // 경비견은 열쇠가 있다. 잠긴 문도 열고 지나가지만 해금된 것은 아니라서, 닫히면 다시 잠긴 문이다.
    void IEnemyDoorway.OpenForEnemy()
    {
        if (!IsNetworkReady || !Object.HasStateAuthority || IsOpen || IsBroken)
        {
            return;
        }

        IsOpen = true;
        AutoCloseTimer = TickTimer.CreateFromSeconds(Runner, enemyOpenSeconds);
    }

    void IEnemyDoorway.TakeBreachHit()
    {
        if (!IsNetworkReady || !Object.HasStateAuthority || IsBroken)
        {
            return;
        }

        BreachHits++;

        if (BreachHits < breachDurability)
        {
            return;
        }

        IsBroken = true;
        IsOpen = true;
        AutoCloseTimer = TickTimer.None;
        Debug.Log($"[ControllableWall] {gameObject.name} 부서짐 — 영구 개방, 본부 조작 불가");
    }

    private void OnBreachChanged()
    {
        ApplyWallState();
        OnStateChanged?.Invoke();
    }

    /// <summary>
    /// 상태 권한 1회: 레벨 데이터의 이 문 항목 → 같은 오브젝트의 DoorLayoutMarker → 기본값(잠김, 건드리지 않음).
    /// 문 Id 는 굽기 도구와 같다(마커가 있으면 마커 Id, 없으면 GameObject 이름).
    /// </summary>
    private void ApplyInitialStateFromLevelData()
    {
        DoorLayoutMarker marker = GetComponent<DoorLayoutMarker>();
        string doorId = marker != null ? marker.Id : gameObject.name;

        bool hasLayoutEntry = TryFindLayoutDoor(doorId, out DoorInitialState layoutState);
        bool hasMarker = TryReadMarkerState(marker, out DoorInitialState markerState);

        if (!DoorInitialStateResolver.TryResolve(hasLayoutEntry, layoutState == DoorInitialState.Unlocked,
                hasMarker, markerState == DoorInitialState.Unlocked, out bool unlocked))
        {
            return;
        }

        IsUnlocked = unlocked;
        IsOpen = false;
        AutoCloseTimer = TickTimer.None;
    }

    private static bool TryFindLayoutDoor(string doorId, out DoorInitialState state)
    {
        state = DoorInitialState.Locked;
        StageLayoutProvider provider = StageLayoutProvider.Current;
        StageLayout layout = provider != null ? provider.Layout : null;

        if (layout == null || string.IsNullOrEmpty(doorId))
        {
            return false;
        }

        for (int i = 0; i < layout.Doors.Count; i++)
        {
            DoorEntry door = layout.Doors[i];

            if (door != null && door.Id == doorId)
            {
                state = door.InitialState;
                return true;
            }
        }

        return false;
    }

    // 마커는 편집용 컴포넌트라 초기 상태를 공개하지 않는다. 굽기와 같은 경로(AppendTo)로 항목을 만들어 읽는다(Spawned 1회).
    private static bool TryReadMarkerState(DoorLayoutMarker marker, out DoorInitialState state)
    {
        state = DoorInitialState.Locked;

        if (marker == null)
        {
            return false;
        }

        var scratch = new StageLayout();
        marker.AppendTo(scratch);

        if (scratch.Doors.Count == 0 || scratch.Doors[0] == null)
        {
            return false;
        }

        state = scratch.Doors[0].InitialState;
        return true;
    }

    /// <summary>
    /// 격벽 해금을 요청(본부 해킹 성공). 상태 권한이 요청자가 단말기 앞인지 확인한다.
    /// </summary>
    public void Unlock()
    {
        Request(WallCommand.Unlock);
    }

    private void DoUnlock()
    {
        IsUnlocked = true;
        Debug.Log($"[ControllableWall] {gameObject.name} 해금 완료");
    }

    /// <summary>
    /// 격벽 열기를 요청(본부). 해금된 격벽만 열린다.
    /// 실제 벽은 사라지고, 미니맵/CCTV 표시는 초록색
    /// </summary>
    public void OpenWall()
    {
        Request(WallCommand.RemoteOpen);
    }

    /// <summary>
    /// 격벽 닫기를 요청(본부).
    /// 실제 벽은 다시 보이고, 미니맵/CCTV 표시는 파란색(해금) 또는 빨간색(잠김)
    /// </summary>
    public void CloseWall()
    {
        Request(WallCommand.RemoteClose);
    }

    private void DoSetOpen(bool open)
    {
        // 본부에서 직접 열고 닫는 것은 수동 조작이다 — 현장 개방의 자동 닫힘 예약을 지운다.
        AutoCloseTimer = TickTimer.None;
        IsOpen = open;
        Debug.Log($"[ControllableWall] {gameObject.name} {(open ? "열림" : "닫힘")}");
    }

    /// <summary>
    /// 해금된 격벽의 열림/닫힘 전환을 요청. 지금 보이는 상태의 반대를 명시적으로 요청한다 —
    /// 그사이 상태가 바뀌었으면 상태 권한이 중복으로 거부한다(엇갈린 두 토글이 원래대로 되돌리지 않게).
    /// </summary>
    public void ToggleWall()
    {
        if (!IsNetworkReady)
        {
            return;
        }

        if (!IsUnlocked)
        {
            Debug.Log($"[ControllableWall] {gameObject.name} 아직 해금되지 않음");
            return;
        }

        Request(IsOpen ? WallCommand.RemoteClose : WallCommand.RemoteOpen);
    }

    /// <summary>
    /// [Networked] 상태가 바뀔 때마다(로컬·원격 무관) 호출된다.
    /// </summary>
    private void OnWallStateChanged()
    {
        ApplyWallState();
        OnStateChanged?.Invoke();
    }

    /// <summary>
    /// 연출 세션(<see cref="ScriptedSessionMode"/>, 지금은 튜토리얼)의 체크포인트 재시도에서 벽 상태를 되돌린다. 상태 권한에서만.
    /// </summary>
    public void RestoreCheckpointState(bool unlocked, bool open)
    {
        if (!ScriptedSessionMode.IsActive || !Object.HasStateAuthority) return;
        IsUnlocked = unlocked;
        IsOpen = open;
        BreachHits = 0;
        IsBroken = false;
        AutoCloseTimer = TickTimer.None;
        ApplyWallState();
        OnStateChanged?.Invoke();
    }

    /// <summary>
    /// 현재 상태를 실제 벽과 미니맵/CCTV 표시용 벽에 반영
    /// </summary>
    private void ApplyWallState()
    {
        // 실제 벽은 색을 바꾸지 않고, 보이기/숨기기만 처리
        bool shouldShowActualWall = !IsOpen;

        bool wreckShown = ShowBreach();

        if (wreckShown || _leavesHidden)
        {
            ShowLeaves(!wreckShown);
        }

        if (IsBroken)
        {
            // 부서진 문짝은 미끄러지지 않는다.
        }
        else if (_slidingDoor != null)
        {
            _slidingDoor.SetOpen(IsOpen);
        }
        else if (actualWallRenderers != null)
        {
            for (int i = 0; i < actualWallRenderers.Length; i++)
            {
                if (actualWallRenderers[i] == null)
                {
                    continue;
                }

                actualWallRenderers[i].enabled = shouldShowActualWall;
            }
        }

        // 실제 벽 Collider도 열리면 OFF, 닫히면 ON
        if (actualWallColliders != null)
        {
            for (int i = 0; i < actualWallColliders.Length; i++)
            {
                if (actualWallColliders[i] == null)
                {
                    continue;
                }

                actualWallColliders[i].enabled = !IsOpen;
            }
        }

        // 열림/닫힘은 렌더러와 콜라이더만 바꾸고 굽힌 NavMesh는 그대로다. 닫힌 채로 구우면
        // 열어도 적의 경로가 막혀 있으므로, 굽기에서는 빼고 닫힘 동안만 장애물로 판 자리를 막는다.
        if (navMeshObstacle != null)
        {
            navMeshObstacle.enabled = !IsOpen;
        }

        // 미니맵/CCTV 표시용 벽만 색상·모양 변경
        if (minimapWallRenderer != null)
        {
            // 잠김 = 빨강, 해금(닫힘) = 파랑, 열림 = 초록 (UI_SPEC 색 의미 규칙)
            // 부서진 문은 파랑으로 굳고 X 를 얹는다(GAME_DESIGN §3.4 Destroyed).
            minimapWallRenderer.material.color = IsBroken ? minimapUnlockedColor : StateColor(IsUnlocked, IsOpen);

            ApplyMinimapShape();
        }

        ApplyWorldIndicator(IsUnlocked || IsBroken, IsOpen && !IsBroken);
    }

    private bool _leavesHidden;

    // 맞은 문은 조각난 문짝이 대신 보여 준다. 닫혀 있는 동안과 부서진 뒤에만 그렇다 — 두 번 맞고 살아남은 문이 열리면
    // 원래 문짝이 미끄러진다. 연출이 없는 문은 부서질 때 그냥 사라진다.
    private bool ShowBreach()
    {
        if (_breakView == null)
        {
            return IsBroken;
        }

        if (IsOpen && !IsBroken)
        {
            return _breakView.Show(0, breachDurability, false, Vector3.zero, Vector3.forward, 0f, Color.white, false);
        }

        // 문틀이 벽에 물려 문짝이 한쪽으로 치우친 문이 있다. 충돌체가 아니라 문짝의 가운데에 맞춘다.
        Vector3 center = _leafBounds.center;
        center.y = _leafBounds.min.y;
        float halfWidth = Mathf.Max(_leafBounds.extents.x, _leafBounds.extents.z);
        return _breakView.Show(
            BreachHits, breachDurability, IsBroken, center, BreachDirection(), halfWidth, PanelTint(IsUnlocked), _spawnedView);
    }

    // 닫혀 있을 때 두 문짝이 차지하는 자리. 열리면 문짝이 옆으로 가므로 미리 잡아 둔다.
    private Bounds _leafBounds;

    private void CacheLeafBounds()
    {
        bool has = false;

        for (int i = 0; actualWallRenderers != null && i < actualWallRenderers.Length; i++)
        {
            if (actualWallRenderers[i] == null)
            {
                continue;
            }

            if (has)
            {
                _leafBounds.Encapsulate(actualWallRenderers[i].bounds);
            }
            else
            {
                _leafBounds = actualWallRenderers[i].bounds;
                has = true;
            }
        }
    }

    // 들이받는 쪽에서 문을 지나는 방향. 가장 가까운 적이 선 쪽의 반대다. 적의 위치는 모든 피어에 복제돼 있다.
    private Vector3 BreachDirection()
    {
        IEnemyDoorway doorway = this;
        Vector3 through = doorway.Through;
        System.Collections.Generic.IReadOnlyList<Pawntom.Enemy.Authoring.EnemyAgent> enemies =
            Pawntom.Enemy.Authoring.EnemyAgent.Active;
        float nearest = 16f; // 4m 안
        float side = 1f;

        for (int i = 0; i < enemies.Count; i++)
        {
            if (enemies[i] == null)
            {
                continue;
            }

            Vector3 offset = enemies[i].transform.position - doorway.Center;
            offset.y = 0f;

            if (offset.sqrMagnitude < nearest)
            {
                nearest = offset.sqrMagnitude;
                side = Vector3.Dot(offset, through) > 0f ? -1f : 1f;
            }
        }

        return through * side;
    }

    private void ShowLeaves(bool show)
    {
        _leavesHidden = !show;

        if (actualWallRenderers == null)
        {
            return;
        }

        for (int i = 0; i < actualWallRenderers.Length; i++)
        {
            if (actualWallRenderers[i] != null)
            {
                actualWallRenderers[i].enabled = show;
            }
        }
    }

    private Color StateColor(bool unlocked, bool open)
    {
        return !unlocked ? minimapClosedColor : (open ? minimapOpenColor : minimapUnlockedColor);
    }

    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

    /// <summary>닫힌 문짝에 섞는 상태색.</summary>
    private Color PanelTint(bool unlocked)
    {
        return Color.Lerp(Color.white, StateColor(unlocked, false), worldTintStrength);
    }

    private MaterialPropertyBlock _worldBlock;
    private Transform _indicatorRoot;
    private Renderer[] _indicatorRenderers;

    /// <summary>
    /// 월드에서 상태를 구분한다: 닫힌 벽에 상태색 틴트 + 바닥 문턱 띠(열려서 벽이 사라져도 남는다).
    /// 색은 미니맵·CCTV 버튼과 같다(잠김 빨강 / 해금 파랑 / 열림 초록).
    /// </summary>
    private void ApplyWorldIndicator(bool unlocked, bool open)
    {
        Color state = StateColor(unlocked, open);

        if (_worldBlock == null)
        {
            _worldBlock = new MaterialPropertyBlock();
        }

        // 1) 닫힌 실제 벽에 상태색을 섞는다. 원래 색(재질)은 건드리지 않고 인스턴스별 값만 바꾼다.
        //    미닫이문은 열리는 동안에도 문짝이 보이므로 닫혀 있을 때의 색을 유지한다. 열림 표시는 램프와 문턱 띠가 한다.
        if (actualWallRenderers != null && worldTintStrength > 0f)
        {
            Color tint = _slidingDoor != null ? PanelTint(unlocked) : Color.Lerp(Color.white, state, worldTintStrength);

            for (int i = 0; i < actualWallRenderers.Length; i++)
            {
                Renderer wallRenderer = actualWallRenderers[i];

                if (wallRenderer == null)
                {
                    continue;
                }

                // 문짝은 재질이 여러 개(몸판·테두리·손잡이)다. 재질마다 제 색에 곱해야 테두리 색이 흰색으로 덮이지 않는다.
                Material[] materials = wallRenderer.sharedMaterials;

                for (int m = 0; m < materials.Length; m++)
                {
                    if (materials[m] == null || !materials[m].HasProperty(BaseColorId))
                    {
                        continue;
                    }

                    wallRenderer.GetPropertyBlock(_worldBlock, m);
                    _worldBlock.SetColor(BaseColorId, materials[m].GetColor(BaseColorId) * tint);
                    wallRenderer.SetPropertyBlock(_worldBlock, m);
                }
            }
        }

        // 2) 문 위 램프와 바닥 문턱 띠.
        EnsureIndicators();

        if (_indicatorRenderers == null)
        {
            return;
        }

        for (int i = 0; i < _indicatorRenderers.Length; i++)
        {
            _worldBlock.Clear();
            _worldBlock.SetColor("_BaseColor", state);
            _indicatorRenderers[i].SetPropertyBlock(_worldBlock);
        }
    }

    /// <summary>
    /// 문 크기를 재는 기준. 루트가 곧 문짝인 격벽도 있고, 루트는 1m 크기로 두고 자식 문짝(Panel)만 늘린 문도 있다.
    /// 뒤쪽을 루트로 재면 띠가 1m 짜리로 바닥 밑에 묻혀 보이지 않는다.
    /// </summary>
    private Transform PanelTransform()
    {
        if (actualWallColliders != null && GetComponent<Collider>() == null)
        {
            for (int i = 0; i < actualWallColliders.Length; i++)
            {
                if (actualWallColliders[i] != null)
                {
                    return actualWallColliders[i].transform;
                }
            }
        }

        return transform;
    }

    // 벽의 자식으로 두지 않는다 — Awake 의 자식 Renderer 자동 탐색에 섞이면 벽이 열릴 때 같이 사라진다.
    private void EnsureIndicators()
    {
        if (_indicatorRoot != null || indicatorMaterial == null)
        {
            return;
        }

        Transform panel = PanelTransform();
        Vector3 lossy = panel.lossyScale;
        bool alongZ = lossy.z >= lossy.x;
        float length = alongZ ? lossy.z : lossy.x;
        float thickness = alongZ ? lossy.x : lossy.z;

        GameObject root = new GameObject("GateIndicators_" + gameObject.name);
        root.transform.SetPositionAndRotation(panel.position, panel.rotation);
        _indicatorRoot = root.transform;

        // 바닥 문턱 띠: 문이 열려 벽이 사라져도 어디가 격벽인지, 어떤 상태인지 남는다.
        // (문 위 램프도 시도했지만 문틀 윗부분에 가려서 보이지 않아 뺐다.) 벽보다 조금만 넓게 해서 양면에서 보이게 한다.
        Vector3 stripSize = alongZ
            ? new Vector3(thickness + 0.15f, 0.04f, length * 0.96f)
            : new Vector3(length * 0.96f, 0.04f, thickness + 0.15f);
        Renderer strip = CreateIndicatorBar("Threshold", new Vector3(0f, -lossy.y * 0.5f + 0.03f, 0f), stripSize);

        _indicatorRenderers = new[] { strip };
    }

    private Renderer CreateIndicatorBar(string barName, Vector3 localPosition, Vector3 size)
    {
        GameObject bar = GameObject.CreatePrimitive(PrimitiveType.Cube);
        bar.name = barName;

        Collider barCollider = bar.GetComponent<Collider>();

        if (barCollider != null)
        {
            // 표시용이라 충돌·길찾기에 관여하지 않는다. (에디터 모드 검증에서도 호출되므로 Play 여부로 가른다)
            if (Application.isPlaying)
            {
                Destroy(barCollider);
            }
            else
            {
                DestroyImmediate(barCollider);
            }
        }

        bar.transform.SetParent(_indicatorRoot, false);
        bar.transform.localPosition = localPosition;
        bar.transform.localScale = size;

        Renderer barRenderer = bar.GetComponent<Renderer>();
        barRenderer.sharedMaterial = indicatorMaterial;
        barRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        barRenderer.receiveShadows = false;

        return barRenderer;
    }

    private Vector3 _minimapBaseScale;
    private bool _minimapScaleCached;
    private Transform _lockIconTransform;

    /// <summary>
    /// 색만으로 구분하지 않도록 모양도 바꾼다. 열림 = 얇은 막대(통로가 뚫린 느낌), 잠김 = 자물쇠 아이콘.
    /// </summary>
    private void ApplyMinimapShape()
    {
        Transform bar = minimapWallRenderer.transform;

        if (!_minimapScaleCached)
        {
            _minimapBaseScale = bar.localScale;
            _minimapScaleCached = true;
        }

        bar.localScale = _minimapBaseScale;

        // 각진 큐브 대신 모서리가 둥근 알약 모양 평면으로 바꾼다. 열림이면 가운데를 비워
        // 양 끝 문틀 조각만 남긴다(통로가 뚫린 느낌). 닫힘은 한 덩어리 알약.
        if (roundedMinimapShape)
        {
            MeshFilter meshFilter = minimapWallRenderer.GetComponent<MeshFilter>();

            if (meshFilter != null)
            {
                Mesh previous = _minimapPillMesh;
                _minimapPillMesh = RoundedShapes.BuildBarMesh(bar.lossyScale, IsUnlocked && IsOpen && !IsBroken, 0.25f);
                meshFilter.sharedMesh = _minimapPillMesh;

                if (previous != null)
                {
                    DestroyMesh(previous);
                }
            }
        }
        else if (IsUnlocked && IsOpen && !IsBroken)
        {
            Vector3 scale = _minimapBaseScale;

            // 두께 축 = 수평 두 축 중 작은 쪽. 길이(문 폭)는 그대로 둔다.
            if (scale.x <= scale.z)
            {
                scale.x *= openThicknessRatio;
            }
            else
            {
                scale.z *= openThicknessRatio;
            }

            bar.localScale = scale;
        }

        UpdateMapIcon(IsBroken ? RoundedShapes.CrossSprite : (IsUnlocked ? null : lockIcon));
    }

    private Mesh _minimapPillMesh;

    private static void DestroyMesh(Mesh mesh)
    {
        // 에디터 모드 테스트에서는 Destroy 가 허용되지 않는다.
        if (Application.isPlaying)
        {
            Destroy(mesh);
        }
        else
        {
            DestroyImmediate(mesh);
        }
    }

    private void UpdateMapIcon(Sprite sprite)
    {
        bool show = sprite != null;

        if (_lockIconTransform == null)
        {
            if (!show)
            {
                return;
            }

            // 표시용 막대의 부모는 비균일 스케일이라 아이콘이 찌그러진다. 씬 루트에 따로 둔다.
            // 격벽의 자식으로도 두지 않는다(Awake 의 자식 Renderer 자동 탐색에 섞이지 않게).
            GameObject icon = new GameObject("GateLockIcon_" + gameObject.name);
            icon.layer = minimapWallRenderer.gameObject.layer;

            SpriteRenderer spriteRenderer = icon.AddComponent<SpriteRenderer>();
            spriteRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            spriteRenderer.receiveShadows = false;
            spriteRenderer.sortingOrder = 5;

            _lockIconTransform = icon.transform;
        }

        if (show)
        {
            _lockIconTransform.GetComponent<SpriteRenderer>().sprite = sprite;
            _lockIconTransform.localScale = Vector3.one * (lockIconSize / Mathf.Max(0.01f, sprite.bounds.size.x));

            Bounds bounds = minimapWallRenderer.bounds;
            _lockIconTransform.position = new Vector3(bounds.center.x, bounds.max.y + 0.05f, bounds.center.z);
            _lockIconTransform.rotation = Quaternion.Euler(90f, 0f, 0f); // 위에서 내려다보는 미니맵 카메라를 향한다
        }

        _lockIconTransform.gameObject.SetActive(show);
    }

    private void OnDestroy()
    {
        if (_lockIconTransform != null)
        {
            Destroy(_lockIconTransform.gameObject);
        }

        if (_minimapPillMesh != null)
        {
            DestroyMesh(_minimapPillMesh);
        }

        if (_indicatorRoot != null)
        {
            Destroy(_indicatorRoot.gameObject);
        }
    }
}
