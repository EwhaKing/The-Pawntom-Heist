using Fusion;
using Pawntom.Enemy.Adapters;
using Pawntom.Network;
using UnityEngine;

/// <summary>
/// ControllableLight
///
/// 담당:
/// - 실제 맵의 전등 ON/OFF 상태 관리
/// - 해킹 전에는 조작 불가
/// - 해킹 성공 시 해금 + 소등, <see cref="autoRelightSeconds"/> 뒤 자동 점등(GAME_DESIGN §3.4 전등)
/// - 본부 단말기에서는 <b>한 번만</b> 쓸 수 있다: 해금(=사용됨) 뒤에는 다시 끄지 못한다(지도 버튼이 회색이 된다)
/// - 꺼져 있는 동안 방 범위를 <see cref="EnemyDarkness"/> 에 등록 → 적 시야 거리 감소, 내 카메라가 들어오면 야간 투시(<see cref="NightVisionView"/>)
/// - 방 범위는 같은 오브젝트의 BoxCollider(트리거). 본부 지도의 점 버튼 위치·소등 구역 표시도 이 박스로 그린다(TerminalRoomDeviceLayer)
///
/// 네트워크:
/// - 해금·소등·재점등 타이머는 [Networked] — 상태 권한(호스트)만 쓴다. 늦게 들어온 참가자도 같은 상태를 받는다.
/// - 공개 조작 메서드(Unlock/UnlockAndTurnOff/TurnOn/TurnOff/ToggleLight)는 "요청"이다. 클라이언트는 RPC 로 보내고,
///   상태 권한이 요청자(RpcInfo.Source)의 생존·단말기 위치·구역 발견·상태 전이·쿨다운을 다시 판정한다(<see cref="LightCommandRule"/>).
///   거부되면 요청자에게만 <see cref="LocalRequestRejected"/> 로 알린다. 호출 직후 상태가 바뀌었다고 가정하지 않는다.
/// - 조명·램프 색·어둠 오브젝트는 상태 변경 감지(OnChangedRender)와 Spawned 에서 모든 피어가 반영한다.
///
/// 사용 위치:
/// - 실제 맵의 RoomLight_01 같은 Empty Object에 붙임 (같은 오브젝트에 NetworkObject 필요)
///
/// 주의:
/// - 구역 발견 여부는 여기서 관리하지 않음 — DiscoverableArea 가 담당
/// </summary>
public class ControllableLight : NetworkBehaviour
{
    [Header("State (시작 값 — 세션 중 실제 값은 상태 권한이 동기화)")]
    [SerializeField] private bool isUnlocked;
    [SerializeField] private bool isOn = true;

    [Header("Rule")]
    [Tooltip("소등 후 자동으로 다시 켜질 때까지의 시간(초). GAME_DESIGN §3.4: 5초. 0 이면 자동 점등하지 않음")]
    [SerializeField, Min(0f)] private float autoRelightSeconds = 5f;

    [Tooltip("이 전등이 속한 구역. 연결하면 상태 권한이 '발견된 구역인지'도 검증한다. 비우면 검사하지 않음")]
    [SerializeField] private DiscoverableArea area;

    [Header("Room")]
    [Tooltip("이 전등이 끄는 방 범위(트리거 BoxCollider). 비우면 같은 오브젝트의 BoxCollider 를 쓴다.\n" +
             "어둠(적 시야 감소·야간 투시)과 본부 지도 표시가 이 범위를 쓴다. 아래 Target Lights 가 비어 있으면 이 범위 안의 조명을 모은다")]
    [SerializeField] private BoxCollider roomBounds;

    [Tooltip("켜면 벽·문으로 막힌 방 모양을 자동으로 찾아 소등 범위로 쓴다(복도 제외). BoxCollider 가 있으면 그 안에서만, 없으면 반경 20m 안에서 찾는다")]
    [SerializeField] private bool fitToWalls = true;

    [Header("Actual Lights")]
    [Tooltip("이 구역에서 실제로 켜고 끌 Light 컴포넌트들")]
    [SerializeField] private Light[] targetLights;

    [Header("Optional Visual")]
    [Tooltip("전등 모델(천장 등판 등)을 연결하면 꺼질 때 색을 바꾸고 발광도 함께 끕니다. 비워둬도 됩니다.")]
    [SerializeField] private Renderer[] lampRenderers;

    [Header("Optional Area Overlay")]
    [Tooltip("전등이 꺼졌을 때 실제 월드에 어두운 오브젝트를 켜고 싶으면 연결합니다.")]
    [SerializeField] private GameObject darknessObject;

    [Header("Visual Colors")]
    [SerializeField] private Color lampOnColor = Color.white;
    [SerializeField] private Color lampOffColor = Color.gray;

    [Networked, OnChangedRender(nameof(OnLightStateChanged))]
    private NetworkBool NetUnlocked { get; set; }

    // 기본값(false)이 "켜짐"이 되도록 꺼짐을 저장한다.
    [Networked, OnChangedRender(nameof(OnLightStateChanged))]
    private NetworkBool NetOff { get; set; }

    [Networked] private TickTimer RelightTimer { get; set; }

    /// <summary>상태가 이 피어에 반영될 때(원격 포함).</summary>
    public event System.Action<ControllableLight> StateChanged;

    /// <summary>내(이 피어의) 요청이 상태 권한에서 거부됐다.</summary>
    public static event System.Action<ControllableLight, LightCommand, RequestVerdict> LocalRequestRejected;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        LocalRequestRejected = null;
    }

    private RequestCooldown _cooldown;

    private bool IsNetworkReady => Object != null && Object.IsValid;

    public bool IsUnlocked => IsNetworkReady ? (bool)NetUnlocked : isUnlocked;
    public bool IsOn => IsNetworkReady ? !(bool)NetOff : isOn;

    /// <summary>본부 단말기에서 이미 한 번 썼는가(해금 = 사용됨). 쓴 전등은 다시 조작할 수 없다.</summary>
    public bool IsUsed => IsUnlocked;

    /// <summary>이 전등이 속한 구역(미해금이면 조작 불가). 비어 있으면 검사하지 않는다.</summary>
    public DiscoverableArea Area => area;

    private RoomShape _shape;
    private bool _shapeBuilt;
    private System.Func<Vector3, bool> _shapeContainsXZ;

    /// <summary>벽으로 잘라 낸 방 모양(처음 쓸 때 한 번 계산). 꺼져 있거나 못 찾으면 null — 그때는 박스를 그대로 쓴다.</summary>
    public RoomShape Shape
    {
        get
        {
            if (!_shapeBuilt)
            {
                _shapeBuilt = true;
                _shape = BuildShape();

                if (_shape != null)
                {
                    _shapeContainsXZ = _shape.ContainsXZ;

                    if (_shape.Leaked)
                    {
                        Debug.LogWarning($"[ControllableLight] {name}: 방이 벽·문으로 다 막혀 있지 않아 " +
                                         (roomBounds != null ? "BoxCollider 범위" : $"반경 {RoomShape.DefaultSearchRadius}m") +
                                         "에서 잘랐습니다. 문 없는 통로가 있으면 BoxCollider 로 범위를 정해 주세요.", this);
                    }
                }
            }

            return _shape;
        }
    }

    private RoomShape BuildShape()
    {
        BoxCollider box = roomBounds != null ? roomBounds : GetComponent<BoxCollider>();
        Bounds? clip = box != null && box.enabled ? RoomShape.WorldBounds(box) : (Bounds?)null;
        return fitToWalls ? RoomShape.Build(transform.position, clip) : null;
    }

    /// <summary>이 전등이 끄는 방 범위(월드).</summary>
    public Bounds RoomBounds
    {
        get
        {
            if (Shape != null)
            {
                return Shape.Bounds;
            }

            if (roomBounds != null)
            {
                return roomBounds.bounds;
            }

            return new Bounds(transform.position, new Vector3(6f, 3f, 6f));
        }
    }

    private void Awake()
    {
        if (roomBounds == null)
        {
            roomBounds = GetComponent<BoxCollider>();
        }

        if (roomBounds != null)
        {
            roomBounds.isTrigger = true; // 방 범위 표시용이라 아무것도 막지 않는다
        }

        if (targetLights == null || targetLights.Length == 0)
        {
            targetLights = GetComponentsInChildren<Light>(true);
        }

        if ((targetLights == null || targetLights.Length == 0) && (Shape != null || roomBounds != null))
        {
            targetLights = CollectLightsInRoom();
        }

        ApplyLightState();
    }

    private void OnDestroy()
    {
        EnemyDarkness.Clear(this);
    }

    // 방 범위(수평) 안에 있는 씬의 조명을 모은다. 이 전등이 조명 오브젝트를 자식으로 두지 않았을 때 쓴다.
    private Light[] CollectLightsInRoom()
    {
        Bounds room = RoomBounds;
        Light[] all = FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        System.Collections.Generic.List<Light> inside = new System.Collections.Generic.List<Light>();

        for (int i = 0; i < all.Length; i++)
        {
            Light candidate = all[i];

            if (candidate == null || candidate.type == LightType.Directional || candidate.gameObject.scene != gameObject.scene)
            {
                continue;
            }

            // 경보등은 방의 전등이 아니다. 함께 모으면 평소에도 켜지고, 구역 소등에 꺼진다.
            if (candidate.GetComponentInParent<AlarmBeacon>(true) != null)
            {
                continue;
            }

            Vector3 p = candidate.transform.position;
            bool insideRoom = Shape != null
                ? Shape.ContainsXZ(p)
                : p.x >= room.min.x && p.x <= room.max.x && p.z >= room.min.z && p.z <= room.max.z;

            if (insideRoom)
            {
                inside.Add(candidate);
            }
        }

        return inside.ToArray();
    }

    public override void Spawned()
    {
        _cooldown = new RequestCooldown(HostRequesters.SecondsToTicks(Runner, HostRequesters.DefaultCooldownSeconds));

        if (Object.HasStateAuthority)
        {
            // 인스펙터의 시작 값을 네트워크 상태로 옮긴다(호스트 1회).
            NetUnlocked = isUnlocked;
            NetOff = !isOn;
            RelightTimer = TickTimer.None;
        }

        ApplyLightState();
        _shownOn = IsOn;
        StateChanged?.Invoke(this);
    }

    public override void Despawned(NetworkRunner runner, bool hasState)
    {
        _cooldown?.Clear();
    }

    public override void FixedUpdateNetwork()
    {
        if (!Object.HasStateAuthority || !NetOff || !RelightTimer.Expired(Runner))
        {
            return;
        }

        RelightTimer = TickTimer.None;
        NetOff = false;
        Debug.Log($"[ControllableLight] 자동 점등: {gameObject.name}");
    }

    // ───────── 요청 (모든 피어에서 호출 가능) ─────────

    /// <summary>전등 조작을 해금(요청).</summary>
    public void Unlock()
    {
        Request(LightCommand.Unlock);
    }

    /// <summary>미니게임 성공: 해금과 소등을 한 요청으로 보낸다.</summary>
    public void UnlockAndTurnOff()
    {
        Request(LightCommand.UnlockAndTurnOff);
    }

    /// <summary>전등 ON(요청)</summary>
    public void TurnOn()
    {
        Request(LightCommand.TurnOn);
    }

    /// <summary>전등 OFF(요청). 꺼지면 자동 점등 타이머가 걸린다.</summary>
    public void TurnOff()
    {
        Request(LightCommand.TurnOff);
    }

    /// <summary>
    /// 해금된 전등의 ON/OFF 전환(요청). 지금 보이는 상태의 반대를 명시적으로 요청한다 —
    /// 상태가 이미 바뀌어 있으면 상태 권한이 중복으로 거부한다(엇갈린 두 번의 토글이 원래대로 되돌리지 않게).
    /// </summary>
    public void ToggleLight()
    {
        if (!IsUnlocked)
        {
            Debug.Log($"[ControllableLight] 아직 해금되지 않은 전등입니다: {gameObject.name}");
            return;
        }

        Request(IsOn ? LightCommand.TurnOff : LightCommand.TurnOn);
    }

    private void Request(LightCommand command)
    {
        if (!IsNetworkReady)
        {
            ApplyOffline(command);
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
        HandleRequest(info.Source, (LightCommand)command);
    }

    // ───────── 상태 권한 ─────────

    private void HandleRequest(PlayerRef source, LightCommand command)
    {
        if (!Object.HasStateAuthority)
        {
            return;
        }

        int tick = Runner.Tick.Raw;
        RequesterFacts requester = HostRequesters.ForTerminal(source, _cooldown, tick);
        bool discovered = area == null || area.IsDiscovered;
        RequestVerdict verdict = LightCommandRule.Evaluate(command, NetUnlocked, !(bool)NetOff, discovered, requester);

        if (verdict != RequestVerdict.Accepted)
        {
            Reject(source, command, verdict);
            return;
        }

        _cooldown.Record(HostRequesters.Key(source), tick);
        Apply(command);
    }

    private void Apply(LightCommand command)
    {
        switch (command)
        {
            case LightCommand.Unlock:
                NetUnlocked = true;
                Debug.Log($"[ControllableLight] 전등 해금 완료: {gameObject.name}");
                break;

            case LightCommand.UnlockAndTurnOff:
                NetUnlocked = true;
                SetOffOnAuthority();
                break;

            case LightCommand.TurnOff:
                SetOffOnAuthority();
                break;

            case LightCommand.TurnOn:
                RelightTimer = TickTimer.None;
                NetOff = false;
                Debug.Log($"[ControllableLight] 전등 켜짐: {gameObject.name}");
                break;
        }
    }

    private void SetOffOnAuthority()
    {
        NetOff = true;
        RelightTimer = autoRelightSeconds > 0f
            ? TickTimer.CreateFromSeconds(Runner, autoRelightSeconds)
            : TickTimer.None;
        Debug.Log($"[ControllableLight] 전등 꺼짐: {gameObject.name} (자동 점등 {autoRelightSeconds}초)");
    }

    private void Reject(PlayerRef source, LightCommand command, RequestVerdict verdict)
    {
        Debug.Log($"[ControllableLight] {gameObject.name} {command} 요청 거부: {verdict}");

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
        Debug.Log($"[ControllableLight] {gameObject.name} 내 요청 거부됨: {(LightCommand)command} / {(RequestVerdict)verdict}");
        LocalRequestRejected?.Invoke(this, (LightCommand)command, (RequestVerdict)verdict);
    }

    // ───────── 보여주기 (모든 피어) ─────────

    private void OnLightStateChanged()
    {
        ApplyLightState();

        if (_shownOn == false && IsOn && isActiveAndEnabled)
        {
            RestartFlicker();
        }

        _shownOn = IsOn;
        StateChanged?.Invoke(this);
    }

    // 다시 켜질 때 형광등처럼 몇 번 깜빡인 뒤 자리를 잡는다. 짝수 구간은 켜짐, 홀수 구간은 꺼짐(초).
    // 보이는 것만 흔든다 — 적 시야·야간 투시는 상태가 바뀐 순간 이미 원래대로 돌아왔다.
    private static readonly float[] FlickerSeconds = { 0.05f, 0.09f, 0.04f, 0.17f, 0.10f, 0.06f };
    private bool? _shownOn;
    private Coroutine _flicker;

    private void RestartFlicker()
    {
        if (_flicker != null)
        {
            StopCoroutine(_flicker);
        }

        _flicker = StartCoroutine(Flicker());
    }

    private System.Collections.IEnumerator Flicker()
    {
        for (int i = 0; i < FlickerSeconds.Length; i++)
        {
            ShowLights(i % 2 == 0);
            float until = Time.time + FlickerSeconds[i];

            while (Time.time < until)
            {
                yield return null;
            }

            // 깜빡이는 사이 다시 꺼졌으면 꺼진 채로 둔다.
            if (!IsOn)
            {
                break;
            }
        }

        ShowLights(IsOn);
        _flicker = null;
    }

    // NetworkObject 가 없는 씬(전환기)·세션 없는 미리보기에서는 예전처럼 로컬로 바로 반영한다(동기화 없음).
    private void ApplyOffline(LightCommand command)
    {
        switch (command)
        {
            case LightCommand.Unlock:
                isUnlocked = true;
                break;

            case LightCommand.UnlockAndTurnOff:
                isUnlocked = true;
                isOn = false;
                break;

            case LightCommand.TurnOff:
                if (isUnlocked) isOn = false;
                break;

            case LightCommand.TurnOn:
                if (isUnlocked) isOn = true;
                break;
        }

        ApplyLightState();
        StateChanged?.Invoke(this);
    }

    /// <summary>
    /// 현재 상태를 실제 Light와 선택적 시각 요소에 반영
    /// </summary>
    private void ApplyLightState()
    {
        bool on = IsOn;
        ShowLights(on);

        // 전등이 꺼졌을 때 월드에 어두운 영역 표시용 오브젝트
        if (darknessObject != null)
        {
            darknessObject.SetActive(!on);
        }

        // 꺼져 있는 동안: 적 시야 거리 감소 + 내 카메라가 들어오면 야간 투시.
        if (on)
        {
            EnemyDarkness.Clear(this);
        }
        else
        {
            EnemyDarkness.SetDark(this, RoomBounds, Shape != null ? _shapeContainsXZ : null);
            NightVisionView.EnsureExists();
        }
    }

    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
    private MaterialPropertyBlock _lampBlock;

    // 조명과 전등 모델의 겉모습만 켜고 끈다.
    private void ShowLights(bool on)
    {
        if (targetLights != null)
        {
            for (int i = 0; i < targetLights.Length; i++)
            {
                if (targetLights[i] == null)
                {
                    continue;
                }

                targetLights[i].enabled = on;
            }
        }

        // 실제 전등 모델 색을 바꾸고 싶을 때만 사용
        if (lampRenderers != null)
        {
            for (int i = 0; i < lampRenderers.Length; i++)
            {
                if (lampRenderers[i] == null)
                {
                    continue;
                }

                // 재질을 복제하지 않고 이 렌더러 값만 덮는다. 발광을 함께 끄지 않으면 불이 꺼진 방에서 등판만 환하게 남는다.
                _lampBlock ??= new MaterialPropertyBlock();
                _lampBlock.Clear();
                _lampBlock.SetColor(BaseColorId, on ? lampOnColor : lampOffColor);

                if (!on)
                {
                    _lampBlock.SetColor(EmissionColorId, Color.black);
                }

                lampRenderers[i].SetPropertyBlock(_lampBlock);
            }
        }
    }

#if UNITY_EDITOR
    private RoomShape _gizmoShape;
    private double _gizmoBuiltAt = -10d;

    // 씬에서 선택하면 소등 범위(방 모양)를 어두운 파란색으로 보여 준다.
    private void OnDrawGizmosSelected()
    {
        if (Application.isPlaying)
        {
            Shape?.DrawGizmos(new Color(0.2f, 0.3f, 0.9f, 0.4f));
            return;
        }

        if (UnityEditor.EditorApplication.timeSinceStartup - _gizmoBuiltAt > 0.5d)
        {
            _gizmoBuiltAt = UnityEditor.EditorApplication.timeSinceStartup;
            _gizmoShape = BuildShape();
        }

        _gizmoShape?.DrawGizmos(new Color(0.2f, 0.3f, 0.9f, 0.4f));
    }
#endif

    [ContextMenu("TEST Toggle Light")]
    private void TestToggleLight()
    {
        if (IsNetworkReady)
        {
            // 테스트 단축: 상태 권한에서만, 검증 없이 바로 전환.
            if (!Object.HasStateAuthority) return;
            NetUnlocked = true;
            if (NetOff) Apply(LightCommand.TurnOn); else SetOffOnAuthority();
            return;
        }

        isUnlocked = true;
        ApplyOffline(isOn ? LightCommand.TurnOff : LightCommand.TurnOn);
    }
}