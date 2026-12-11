using Fusion;
using Pawntom.Enemy.Authoring;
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

    private NetworkCharacterController _controller;
    private PlayerData _playerData;
    private InventoryManager _inventory;
    private PlayerParkour _parkour;

    public float WalkSpeed => walkSpeed;
    public float SprintSpeed => sprintSpeed;

    [Networked] public float ViewPitch { get; private set; }
    public Camera ViewCamera => playerCamera;
    private NetworkButtons _previousButtons; // 이전 프레임의 버튼 상태를 저장하는 변수

    private void Awake()
    {
        _controller = GetComponent<NetworkCharacterController>();
        _playerData = GetComponent<PlayerData>();
        _inventory = GetComponent<InventoryManager>();
        _parkour = GetComponent<PlayerParkour>();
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
            }
            return;
        }

        TryStartleHop();

        if (!GetInput(out NetworkInputData input)) { return; }

        HandleLook(input.Look);

        bool wantsToSprint =
            input.Buttons.IsSet((int)InputButton.Sprint) &&
            input.Move.sqrMagnitude > 0f;
        bool isSprinting = CanSprint(wantsToSprint);

        UpdateStamina(isSprinting);

        NetworkButtons pressed =
            input.Buttons.GetPressed(_previousButtons);

        NetworkButtons released =
            input.Buttons.GetReleased(_previousButtons);

        // 벽 매달림·철봉·턱 넘기·도약 중에는 파쿠르가 이번 틱 이동을 맡는다.
        if (_parkour != null && _parkour.Simulate(input, pressed))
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

        if (pressed.IsSet(InputButton.Jump))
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
        // 다른 클라이언트의 비활성 카메라도 관전용 1인칭 시점을 유지합니다.
        if (playerCamera != null && !Object.HasInputAuthority)
            playerCamera.transform.localRotation = Quaternion.Euler(ViewPitch, 0f, 0f);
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
            _playerData.IsDead || !ContactDamageCooldown.ExpiredOrNotRunning(Runner))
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
        if (playerCamera != null) playerCamera.transform.localRotation = Quaternion.identity;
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
