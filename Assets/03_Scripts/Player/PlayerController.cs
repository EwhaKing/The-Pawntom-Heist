using Fusion;
using Pawntom.Enemy.Authoring;
using Pawntom.Stage;
using UnityEngine;

[RequireComponent(typeof(NetworkCharacterController))]
[RequireComponent(typeof(PlayerData))]
public class PlayerController : NetworkBehaviour
{
    [Header("Camera")]
    [SerializeField] private Camera playerCamera;

    [Header("Look")]
    [SerializeField] private float lookSensitivity = 0.1f;
    [SerializeField] private float minPitch = -20f;
    [SerializeField] private float maxPitch = 20f;

    [Header("Movement")]
    [SerializeField] private float walkSpeed = 30f; //걷기 속도
    [SerializeField] private float sprintSpeed = 60f; //달리기 속도

    [Header("Weight (소지 무게에 따른 이동 속도 감소)")]
    [Tooltip("무게 1당 이동 속도가 줄어드는 비율. 0 이면 무게 감속 없음. 구간별 수치는 기획 미확정이라 임시값이다.")]
    [SerializeField, Range(0f, 0.3f)] private float weightSlowPerUnit = 0.06f;

    [Tooltip("무게가 아무리 커도 이 비율 밑으로는 느려지지 않는다.")]
    [SerializeField, Range(0.1f, 1f)] private float minWeightSpeedRatio = 0.5f;

    [Header("Jump")]
    [Tooltip("점프 최고 높이(월드 단위 m). 플레이어 키(CharacterController 31 × 스케일 0.05 = 1.55m) 기준으로 잡는다.\n" +
             "기본값 0.9 는 스케일을 줄이기 전 손맛(키의 약 58%)을 그대로 옮긴 값이다.")]
    [SerializeField, Min(0.01f)] private float jumpHeight = 0.9f;

    [Tooltip("최고점까지 올라가는 시간(초). 짧을수록 처음에 확 튀어 오른다(초기 속도 = 2·높이/시간).\n" +
             "0.38(초기 4.7m/s)은 '처음에 천천히 뜬다'는 피드백이 있어 0.26(초기 6.9m/s)으로 줄였다.")]
    [SerializeField, Min(0.05f)] private float jumpRiseSeconds = 0.26f;

    [Tooltip("떨어질 때 가속도(m/s²). 상승 시간과 따로 둔다 — 상승을 빠르게 해도 낙하 느낌은 그대로.\n" +
             "31.2 = 예전 상승 0.38초 중력(12.47) × fallMultiplier 2.5. 낙하는 이 값이 괜찮다는 피드백.")]
    [SerializeField, Min(0.1f)] private float fallAcceleration = 31.2f;

    [Tooltip("켜면 위 값들에서 중력을 계산해 NetworkCharacterController.gravity·FallMultiplier 를 덮어쓴다.\n" +
             "끄면 NetworkCharacterController 의 중력을 그대로 두고 초기 속도만 높이에 맞춘다.")]
    [SerializeField] private bool deriveGravityFromJump = true;

    [SerializeField, Range(0f, 1f)]
    private float jumpCutMultiplier = 0.45f;

    [Header("Enemy Contact Damage")]
    [Tooltip("기획 수치 확정 전 임시값. 적 접촉 1회당 피해량")]
    [SerializeField, Min(0f)] private float _enemyContactDamage = 25f;
    [SerializeField, Min(0.01f)] private float _contactDamageInterval = 1f;
    [Networked] private TickTimer ContactDamageCooldown { get; set; }

    [Header("Ceiling Vent (천장 덕트. 탈 수 있는 캐릭터는 VentGrille.CanPlayerRide)")]
    [Tooltip("그릴로 끌려 올라가거나 내려오는 데 걸리는 시간(초)")]
    [SerializeField, Min(0.05f)] private float _ventRideSeconds = 0.9f;

    private NetworkCharacterController _controller;
    private PlayerData _playerData;
    private InventoryManager _inventory;
    private PlayerParkour _parkour;
    private CharacterController _body;

    public float WalkSpeed => walkSpeed;
    public float SprintSpeed => sprintSpeed;

    [Networked] public float ViewPitch { get; private set; }
    private PropertyReader<float> _viewPitchReader;
    public Camera ViewCamera => playerCamera;
    private NetworkButtons _previousButtons; // 이전 프레임의 버튼 상태를 저장하는 변수

    private void Awake()
    {
        _controller = GetComponent<NetworkCharacterController>();
        _playerData = GetComponent<PlayerData>();
        _inventory = GetComponent<InventoryManager>();
        _parkour = GetComponent<PlayerParkour>();
        _body = GetComponent<CharacterController>();
        _ventTraveler = new VentTraveler(transform, _body);

        if (playerCamera != null)
        {
            _eyeHeight = playerCamera.transform.position.y - transform.position.y;
        }

        Transform cameraPivot = playerCamera != null && playerCamera.transform.parent != transform ? playerCamera.transform.parent : null;
        PlayerAnimationView animationView = GetComponent<PlayerAnimationView>();
        _ventCrawlView = new VentCrawlView(cameraPivot, animationView != null ? animationView.ModelRoot : null,
            _eyeHeight + _ventTraveler.PivotAboveFloor);
    }

    /// <summary>
    /// 소지 무게에 따른 이동 속도 배율(0.5~1). 가방이 무거울수록 느려진다.
    /// 감속은 이동 속도에만 건다 — 스태미나 소모나 흔적 생성량에는 관여하지 않는다.
    /// </summary>
    private float WeightSpeedRatio()
    {
        if (_inventory == null || weightSlowPerUnit <= 0f)
        {
            return 1f;
        }

        return Mathf.Max(minWeightSpeedRatio, 1f - _inventory.GetTotalWeight() * weightSlowPerUnit);
    }

    [Networked] private TickTimer SprinklerSlowTimer { get; set; }
    [Networked] private float SprinklerSlowRatio { get; set; }

    public void ApplySprinklerSlow(float ratio, float seconds)
    {
        if (Object == null || !Object.IsValid || !Object.HasStateAuthority)
        {
            return;
        }

        SprinklerSlowRatio = Mathf.Clamp(ratio, 0.1f, 1f);
        SprinklerSlowTimer = TickTimer.CreateFromSeconds(Runner, Mathf.Max(0f, seconds));
    }

    public bool IsSprinklerSlowed
    {
        get { return Object != null && Object.IsValid && !SprinklerSlowTimer.ExpiredOrNotRunning(Runner); }
    }

    private float SprinklerSpeedRatio()
    {
        return IsSprinklerSlowed && SprinklerSlowRatio > 0f ? SprinklerSlowRatio : 1f;
    }

    /// <summary>
    /// 플레이어가 생성될 때 호출되는 메서드
    /// </summary>
    public override void Spawned()
    {
        _viewPitchReader = GetPropertyReader<float>(nameof(ViewPitch));

        // 플레이어 스케일을 0.05 로 줄인 뒤에도 NetworkCharacterController 의 중력(-100)·점프 임펄스(60)는
        // 예전 스케일 값 그대로라 최고점이 60²/(2×100) = 18m 였다(키 1.55m). 점프를 "높이·상승 시간"으로 정의하고
        // 거기서 중력과 초기 속도를 계산해 스케일과 무관하게 맞춘다. 모든 피어의 Spawned 에서 같은 값이 들어간다.
        if (deriveGravityFromJump)
        {
            float riseGravity = JumpGravity(jumpHeight, jumpRiseSeconds);
            _controller.gravity = -riseGravity;
            _controller.FallMultiplier = fallAcceleration / riseGravity;
        }

        bool isLocalPlayer = Object.HasInputAuthority;

        if (playerCamera != null)
        {
            playerCamera.enabled = isLocalPlayer;

            AudioListener listener = playerCamera.GetComponent<AudioListener>();

            if (listener != null)
            {
                listener.enabled = isLocalPlayer;
            }
        }

        if (isLocalPlayer)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
    }

    // 연출용 "깜짝 놀라 펄쩍": 금고가 깨질 때처럼 캐릭터가 놀라 한 번 뛰어오른다. 스태미나·입력과 상관없다.
    private bool _pendingStartleHop;
    private float _startleHopExpire;

    /// <summary>
    /// 캐릭터가 놀라 제자리에서 한 번 펄쩍 뛴다(상태 권한이 있는 쪽에서만 효과가 난다).
    /// 바닥에 닿아 있을 때 실행되고, 0.5초 안에 닿지 못하면 취소된다.
    /// </summary>
    public void RequestStartleHop()
    {
        _pendingStartleHop = true;
        _startleHopExpire = Time.time + 0.5f;
    }

    private void TryStartleHop()
    {
        if (!_pendingStartleHop)
        {
            return;
        }

        if (Time.time > _startleHopExpire || !Object.HasStateAuthority)
        {
            _pendingStartleHop = false;
            return;
        }

        if (!_controller.Grounded)
        {
            return;
        }

        _pendingStartleHop = false;
        float impulse = Mathf.Sqrt(2f * Mathf.Abs(_controller.gravity) * jumpHeight);
        _controller.Jump(false, impulse);
    }

    public override void FixedUpdateNetwork()
    {
        if (_playerData.IsDead)
        {
            _pendingStartleHop = false;

            if (Object.HasStateAuthority || Object.HasInputAuthority)
            {
                _controller.Velocity = Vector3.zero;
                _parkour?.ResetState();
                ResetVentState();
            }
            return;
        }

        // 벽에 붙거나 덕트 입구를 넘는 중이면 이번 틱 이동을 환풍구가 맡는다. 입력이 한 틱 빠져도 멈추지 않게 입력보다 먼저 진행한다.
        bool ventRiding = TickVentRide();
        _ventTraveler.SetCrawling(VentTravelRule.IsCrawling(VentState));
        _ventTraveler.SetEnemyBodiesIgnored(VentState == VentPhase.InDuct);

        if (VentState == VentPhase.None)
        {
            TryStartleHop();
            StepBackFromVaultDoor();
        }

        if (!GetInput(out NetworkInputData input)) { return; }

        HandleLook(input.Look);

        bool interactDown = input.Buttons.IsSet((int)InputButton.Interact);
        bool interactPressed = VentTravelRule.IsPressEdge(interactDown, VentInteractHeld);
        VentInteractHeld = interactDown;

        if (ventRiding || TryUseVent(interactPressed))
        {
            if (Object.HasStateAuthority)
            {
                _playerData.IsSprinting = false;
            }

            _previousButtons = input.Buttons;
            return;
        }

        // 입구 아래 벽을 다 올라와 입구에 닿으면 계속 오르는 것만으로 기어 들어간다.
        if (input.Move.y > VentClimbInput && _parkour != null && _parkour.Mode == ParkourMode.WallCling)
        {
            VentGrille mouth = VentGrille.FindMouth(transform.position);

            if (mouth != null)
            {
                if (TryStartVent(mouth, VentUse.Enter))
                {
                    _previousButtons = input.Buttons;
                    return;
                }

                input.Move.y = 0f; // 들어갈 수 없으면 입구 앞에서 멈춘다. 뚫린 입구를 벽 끝으로 보고 천장 위로 넘어가지 않게.
            }
        }

        bool wantsToSprint =
            input.Buttons.IsSet((int)InputButton.Sprint) &&
            input.Move.sqrMagnitude > 0f;
        bool isSprinting = CanSprint(wantsToSprint);

        UpdateStamina(isSprinting);

        NetworkButtons pressed =
            input.Buttons.GetPressed(_previousButtons);

        NetworkButtons released =
            input.Buttons.GetReleased(_previousButtons);

        // 좁은 덕트 안에서는 걷기만 한다. 점프·파쿠르로 덕트 벽에 붙거나 뚫고 나가지 않게 둘 다 돌리지 않는다.
        bool inDuct = VentState == VentPhase.InDuct;

        // 벽 매달림·철봉·턱 넘기·도약 중에는 파쿠르가 이번 틱 이동을 맡는다.
        if (!inDuct && _parkour != null && _parkour.Simulate(input, pressed))
        {
            _previousButtons = input.Buttons;
            return;
        }

        HandleMove(input.Move, isSprinting);

        // Move 안의 충돌 콜백에서 사망했으면 같은 틱의 점프도 차단합니다.
        if (_playerData.IsDead)
        {
            _controller.Velocity = Vector3.zero;
            return;
        }

        if (!inDuct && pressed.IsSet(InputButton.Jump))
        {
            HandleJump();
        }

        if (released.IsSet(InputButton.Jump))
        {
            HandleJumpReleased();
        }

        _previousButtons = input.Buttons;
    }

    public override void Render()
    {
        // 위아래 시점은 틱에서 정해진다. 좌우 회전(NetworkCharacterController)처럼 틱 사이를 채워야, 화면 주사율이 틱보다 높을 때
        // 위아래로 볼 때만 끊겨 보이지 않는다. 다른 클라이언트의 비활성 카메라(관전용 1인칭 시점)도 같은 방식으로 유지합니다.
        // 내가 죽은 뒤에는 쓰러지는 카메라 연출(PlayerDeathPresentation)이 카메라를 움직이므로 건드리지 않는다.
        if (playerCamera != null && !(Object.HasInputAuthority && _playerData.IsDead))
            playerCamera.transform.localRotation = Quaternion.Euler(SmoothViewPitch(), 0f, 0f);

        // 시뮬레이션을 돌리지 않는 피어(다른 사람의 플레이어)도 같은 키·자세로 맞춘다.
        bool crawling = VentTravelRule.IsCrawling(VentState);
        _ventTraveler.SetCrawling(crawling);
        _ventCrawlView.Tick(crawling, Time.deltaTime);
    }

    private float SmoothViewPitch()
    {
        NetworkBehaviourBufferInterpolator interpolator = new NetworkBehaviourBufferInterpolator(this);
        return interpolator.Valid ? interpolator.Float(_viewPitchReader) : ViewPitch;
    }

    private void OnControllerColliderHit(ControllerColliderHit hit)
    {
        TryApplyEnemyContactDamage(hit.collider);
    }

    private void OnTriggerStay(Collider other)
    {
        TryApplyEnemyContactDamage(other);
    }

    private void TryApplyEnemyContactDamage(Collider other)
    {
        if (Object == null || !Object.IsValid || !Object.HasStateAuthority ||
            _playerData.IsDead || IsInsideVent || !ContactDamageCooldown.ExpiredOrNotRunning(Runner))
        {
            return;
        }

        EnemyAgent enemy = other.GetComponentInParent<EnemyAgent>();
        // PlayerData 의 접촉 피해와 같은 규칙: 추격 중이고 스턴이 아닐 때만 문다.
        // 순찰 중 스친 접촉은 감지(경계→추격)로 이어질 뿐 물지 않는다(예전에는 이 경로만 순찰 중에도 물었다).
        if (enemy == null || !enemy.isActiveAndEnabled ||
            !Pawntom.Enemy.Core.EnemyActionGate.CanBite(enemy.State, enemy.IsStunned))
        {
            return;
        }

        _playerData.ApplyDamage(_enemyContactDamage);
        enemy.Stun(enemy.Settings.Attack.StunSecondsAfterAttack);
        ContactDamageCooldown = TickTimer.CreateFromSeconds(
            Runner, Mathf.Max(0.01f, _contactDamageInterval));
    }

    /// <summary>체크포인트 재시도로 되살아날 때 시점·버튼 기록·접촉 피해 쿨다운을 처음 상태로.</summary>
    public void ResetLookForRespawn()
    {
        ViewPitch = 0f;
        _previousButtons = default;
        ContactDamageCooldown = TickTimer.None;
        _parkour?.ResetState();
        ClearVentState();
        if (playerCamera != null) playerCamera.transform.localRotation = Quaternion.identity;
    }

    // ───────────────────────── 천장 덕트 ─────────────────────────
    // 네트워크 입력의 Interact 를 틱 안에서 판정한다. 호스트와 내 클라이언트(예측)가 같은 코드를 돌리고, 그릴은 각자의
    // 시뮬레이션 위치·시점으로 직접 고른다. 클라이언트가 위치나 그릴을 보내지 않으므로 믿어야 할 값이 없다.
    // 진행 상태는 전부 [Networked] 라 되돌려 다시 돌려도 같은 결과가 나오고, 호스트의 판정과 다르면 호스트 값으로 맞춰진다.

    private const float DefaultEyeHeight = 0.8f;

    // 아이템 줍기에 쓴 누름이 늦게 도착한 입력 틱에서 환풍구 출입으로 또 쓰이지 않게 막는 시간.
    private const float VentLockSeconds = 0.25f;

    private const float VentClimbInput = 0.1f;

    [Networked] private VentPhase VentState { get; set; }
    [Networked] private Vector3 VentFrom { get; set; }
    [Networked] private Vector3 VentAxis { get; set; } // 입구 아래 벽 앞의 세로축(X·Z 만 쓴다)
    [Networked] private Vector3 VentTo { get; set; }   // 덕트 안에 있는 동안에는 덕트 바닥 높이의 기준으로 남는다
    [Networked] private float VentYaw { get; set; }
    [Networked] private float VentElapsed { get; set; }

    // 누름 판정용 직전 상태. _previousButtons 는 되돌려지지 않는 로컬 값이라 재시뮬레이션에서 없는 누름이 생길 수 있어 따로 둔다.
    [Networked] private NetworkBool VentInteractHeld { get; set; }
    [Networked] private TickTimer VentLockTimer { get; set; }

    private VentTraveler _ventTraveler;
    private VentCrawlView _ventCrawlView;
    private float _eyeHeight = DefaultEyeHeight;

    /// <summary>입구 아래 벽에 뛰어 붙거나 덕트 입구를 넘는 중이다(다른 상호작용을 받지 않는다).</summary>
    public bool IsVentRiding
    {
        get { return Object != null && Object.IsValid && VentTravelRule.IsRiding(VentState); }
    }

    /// <summary>덕트 입구를 넘는 중이거나 덕트 안에 있다(<see cref="VentTravelRule.IsInsideVent"/>).</summary>
    public bool IsInsideVent
    {
        get { return Object != null && Object.IsValid && VentTravelRule.IsInsideVent(VentState); }
    }

    /// <summary>
    /// 지금 자세로 쓸 수 있는 그릴. 안내 표시(PlayerInteraction)와 틱 판정이 함께 쓴다. 캐릭터 종류는 보지 않는다.
    /// </summary>
    /// <param name="loose">true 면 조금 넓게, 파쿠르 중에도 찾는다(<see cref="VentTravelRule.TryScoreMount"/>).</param>
    public VentGrille FindVentTarget(bool loose, out VentUse use)
    {
        use = VentUse.None;

        if (!VentGrille.Any || (!loose && IsParkourActive))
        {
            return null;
        }

        Vector3 feet = transform.position;
        Vector3 eye = feet + Vector3.up * _eyeHeight;
        Vector3 look = Quaternion.Euler(ViewPitch, transform.eulerAngles.y, 0f) * Vector3.forward;
        VentGrille grille = VentGrille.Find(feet, look, loose, out use);

        if (grille != null && use == VentUse.Mount && !_ventTraveler.HasClearPath(eye, grille))
        {
            use = VentUse.None;
            return null;
        }

        return grille;
    }

    /// <summary>호스트가 이 플레이어의 누름을 다른 상호작용(아이템 줍기)에 썼다. 잠깐 환풍구를 타지 않는다.</summary>
    public void NotifyInteractionConsumed()
    {
        if (Object.HasStateAuthority)
        {
            VentLockTimer = TickTimer.CreateFromSeconds(Runner, VentLockSeconds);
        }
    }

    private bool IsParkourActive
    {
        get { return _parkour != null && _parkour.Mode != ParkourMode.None; }
    }

    private bool TryUseVent(bool pressed)
    {
        if (!pressed)
        {
            return false;
        }

        VentGrille grille = FindVentTarget(false, out VentUse use);
        return grille != null && TryStartVent(grille, use);
    }

    /// <summary>붙기·들어가기·나오기를 시작한다. 지금 할 수 없으면 false.</summary>
    private bool TryStartVent(VentGrille grille, VentUse use)
    {
        VentDecision decision = VentTravelRule.Decide(new VentUseRequest
        {
            Pressed = true,
            Target = use,
            CatAllowed = VentGrille.CanPlayerRide(_playerData),
            Dead = _playerData.IsDead,
            Parkouring = IsParkourActive,
            Locked = !VentLockTimer.ExpiredOrNotRunning(Runner),
            Phase = VentState,
        });

        Vector3 lift = Vector3.up * _ventTraveler.PivotAboveFloor;
        Vector3 target;
        bool isFree;
        VentPhase phase;

        switch (decision)
        {
            case VentDecision.Mount:
                if (_parkour == null || !_parkour.CanCling)
                {
                    FlashVentWarning("지쳐서 벽에 매달릴 수 없습니다");
                    return false;
                }

                phase = VentPhase.Mounting;
                target = LevelLayoutData.ToUnity(VentTravelRule.MountPoint(LevelLayoutData.ToStage(transform.position),
                    LevelLayoutData.ToStage(grille.FloorPoint), LevelLayoutData.ToStage(grille.Into))) + lift;
                isFree = _ventTraveler.CanHangAt(target);
                break;

            case VentDecision.Exit:
                phase = VentPhase.Dropping;
                target = LevelLayoutData.ToUnity(VentTravelRule.HangPoint(
                    LevelLayoutData.ToStage(grille.FloorPoint), LevelLayoutData.ToStage(grille.DuctPoint))) + lift;
                isFree = _ventTraveler.CanHangAt(target);
                break;

            case VentDecision.Enter:
                phase = VentPhase.Climbing;
                isFree = _ventTraveler.TryFindLanding(grille.DuctPoint, grille.Yaw, true, out target);
                break;

            case VentDecision.DeniedCat:
                FlashVentWarning(grille.BlockedMessage);
                return false;

            default:
                return false;
        }

        if (!isFree)
        {
            FlashVentWarning("환풍구 건너편이 막혀 있습니다");
            return false;
        }

        VentFrom = transform.position;
        VentAxis = phase == VentPhase.Dropping ? target : transform.position;
        VentTo = target;
        VentYaw = grille.Yaw;
        VentElapsed = 0f;
        VentState = phase;
        _parkour?.ResetState();
        _ventTraveler.SetCrawling(VentTravelRule.IsCrawling(VentState));
        _controller.Velocity = Vector3.zero;
        _controller.Grounded = false;
        return true;
    }

    private void FlashVentWarning(string message)
    {
        if (Runner.IsForward && Object.HasInputAuthority)
        {
            InteractPrompt.Flash(message, InteractPrompt.WarningColor);
        }
    }

    /// <returns>이번 틱 이동을 환풍구가 맡았다.</returns>
    private bool TickVentRide()
    {
        if (!Object.HasStateAuthority && !Object.HasInputAuthority)
        {
            return false;
        }

        if (!VentTravelRule.IsRiding(VentState))
        {
            // 텔레포트 등으로 덕트를 떠났으면 점프·파쿠르 금지가 남지 않게 푼다.
            if (VentState == VentPhase.InDuct && VentTravelRule.HasLeftDuct(transform.position.y, VentTo.y))
            {
                VentState = VentPhase.None;
            }

            return false;
        }

        VentElapsed += Runner.DeltaTime;
        bool mounting = VentState == VentPhase.Mounting;
        float progress = VentTravelRule.Progress(VentElapsed, mounting ? VentTravelRule.MountSeconds : _ventRideSeconds);
        Vector3 before = transform.position;

        if (progress >= 1f)
        {
            bool intoDuct = VentState == VentPhase.Climbing;

            if (intoDuct)
            {
                VentTo = _ventTraveler.ResolveArrival(VentTo, VentYaw, true);
            }

            _ventTraveler.SetPosition(VentTo);
            VentState = VentTravelRule.PhaseAfterArrival(VentState);
            _controller.Velocity = Vector3.zero;
            _controller.Grounded = intoDuct;

            if (!intoDuct)
            {
                // 여기부터는 벽타기가 맡는다. 나올 때 누르고 있던 W 로 곧바로 다시 올라가지 않게 한 번 떼게 한다.
                _parkour?.ClingTo(Quaternion.Euler(0f, VentYaw, 0f) * Vector3.back, !mounting);
            }

            return true;
        }

        StageVector from = LevelLayoutData.ToStage(VentFrom);
        StageVector to = LevelLayoutData.ToStage(VentTo);
        Vector3 target = LevelLayoutData.ToUnity(mounting
            ? VentTravelRule.EvaluateMount(from, to, progress)
            : VentTravelRule.Evaluate(from, LevelLayoutData.ToStage(VentAxis), to, progress));
        _ventTraveler.SetPosition(target);
        _controller.Velocity = (target - before) * Runner.TickRate;
        _controller.Grounded = false;
        return true;
    }

    /// <summary>사망: 입구를 넘던 몸이 공중에 멈추지 않게 입구 아래 바닥에 두고 상태를 지운다.</summary>
    private void ResetVentState()
    {
        if (VentTravelRule.IsRiding(VentState))
        {
            _ventTraveler.SetCrawling(false);
            _ventTraveler.SetPosition(VentState == VentPhase.Dropping ? VentTo : VentFrom);
            _ventTraveler.SettleOnFloor();
        }

        ClearVentState();
    }

    private void ClearVentState()
    {
        VentState = VentPhase.None;
        _ventTraveler.SetEnemyBodiesIgnored(false);
        _ventTraveler.SetCrawling(false);
        VentElapsed = 0f;
        VentLockTimer = TickTimer.None;
        VentInteractHeld = true; // 키를 누른 채 되살아나도 한 번 떼기 전까지는 누름으로 세지 않는다
    }

    // 금고 문이 열리는 동안 그 앞에 서 있으면 문에 몸이 뚫리지 않게 뒤로 물러난다.
    // 호스트와 내 클라이언트(예측)가 각자의 문을 보고 같은 규칙으로 움직인다.
    private void StepBackFromVaultDoor()
    {
        if ((Object.HasStateAuthority || Object.HasInputAuthority) && !IsParkourActive &&
            VaultDoorView.TryStepBack(transform.position, _body.radius * transform.lossyScale.x, _controller.Velocity,
                Runner.DeltaTime, out Vector3 step))
        {
            _body.Move(step);
        }
    }

    private void HandleMove(Vector2 moveInput, bool isSprinting)
    {
        if (Object.HasStateAuthority)
        {
            _playerData.IsSprinting = isSprinting;
        }

        moveInput = Vector2.ClampMagnitude(moveInput, 1f); //벡터가 1을 넘지 않도록 제한

        Vector3 moveDirection = transform.forward * moveInput.y + transform.right * moveInput.x;

        moveDirection.y = 0f;

        // 치트 배율은 [Networked] 플래그에서 읽는다: 입력 권한의 예측과 호스트가 같은 값을 써서 되돌림이 없다.
        float moveSpeed = (isSprinting ? sprintSpeed : walkSpeed) * WeightSpeedRatio() * SprinklerSpeedRatio()
            * Pawntom.Player.Core.CheatModifiers.MoveSpeedMultiplier(_playerData.CheatEnabled);

        _controller.maxSpeed = moveSpeed;

        // NetworkCharacterController.Move 는 이동 후 속도를 "실제 이동량 × TickRate"로 다시 계산한다.
        // 그래서 바닥 겹침 해소·계단 오르기처럼 CharacterController 가 몸을 밀어 올린 거리까지 위쪽 속도가 된다
        // (스폰 직후 바닥에 13cm 겹친 것을 밀어내면 0.13×64 ≈ 8m/s 로 튀어 올라 공중에서 떨어졌다).
        // 이동 전 세로 속도(점프 중이면 점프 속도)보다 큰 위쪽 속도는 입력이 만든 것이 아니므로 잘라 낸다.
        float verticalBeforeMove = _controller.Velocity.y;
        _controller.Move(moveDirection);

        Vector3 velocity = _controller.Velocity;
        float maxUpward = Mathf.Max(verticalBeforeMove, 0f);

        if (velocity.y > maxUpward)
        {
            velocity.y = maxUpward;
            _controller.Velocity = velocity;
        }
    }

    private void HandleLook(Vector2 lookInput)
    {
        float yaw = lookInput.x * lookSensitivity;
        float pitchDelta = lookInput.y * lookSensitivity;

        // 좌우 회전은 플레이어 몸 전체에 적용
        transform.Rotate(Vector3.up * yaw);

        // 위아래 회전은 카메라에만 적용
        ViewPitch = Mathf.Clamp(ViewPitch - pitchDelta, minPitch, maxPitch);

        if (playerCamera != null)
        {
            playerCamera.transform.localRotation = Quaternion.Euler(ViewPitch, 0f, 0f);
        }
    }

    private void HandleJumpReleased()
    {
        _controller.CutJump(jumpCutMultiplier);
    }

    private void HandleJump()
    {
        if (_playerData.IsExhausted ||
            !_controller.Grounded ||
            !_playerData.HasStamina(_playerData.JumpStaminaCost))
        {
            return;
        }

        // 비용이 0 이면(점프 무소모) 깎지 않는다. TryConsumeStamina 는 0 을 실패로 돌려준다.
        if (_playerData.JumpStaminaCost > 0f &&
            Object.HasStateAuthority &&
            !_playerData.TryConsumeStamina(_playerData.JumpStaminaCost))
        {
            return;
        }

        // NetworkCharacterController.jumpImpulse(예전 스케일 값)는 쓰지 않는다. 목표 높이에 필요한 초기 속도를 넘긴다.
        // v0 = sqrt(2·g·h). 중력을 직접 계산했으면 2h/t 와 같다.
        float impulse = Mathf.Sqrt(2f * Mathf.Abs(_controller.gravity) * jumpHeight);
        _controller.Jump(false, impulse);
    }

    /// <summary>높이 h 를 t 초 만에 오르는 등감속 운동의 중력 크기: g = 2h / t².</summary>
    private static float JumpGravity(float height, float riseSeconds)
    {
        return 2f * height / (riseSeconds * riseSeconds);
    }

    private bool CanSprint(bool wantsToSprint)
    {
        if (!wantsToSprint ||
            _playerData.IsParkouring ||
            (_parkour != null && _parkour.Mode != ParkourMode.None) ||
            _playerData.IsExhausted)
        {
            return false;
        }

        return _playerData.CurrentStamina > 0f;
    }

    private void UpdateStamina(bool isSprinting)
    {
        if (!Object.HasStateAuthority)
        {
            return;
        }

        if (_playerData.IsParkouring)
        {
            float parkourCost = _playerData.ParkourStaminaCost * Runner.DeltaTime;

            if (!_playerData.TryConsumeStamina(parkourCost))
            {
                _playerData.StopParkour();
            }

            return;
        }

        if (isSprinting)
        {
            _playerData.TryConsumeStamina(
                _playerData.SprintStaminaCost * Runner.DeltaTime
            );
            return;
        }

        if (!_controller.Grounded)
        {
            return;
        }

        _playerData.RestoreStamina(
            _playerData.StaminaRegenRate * Runner.DeltaTime
        );
    }
}
