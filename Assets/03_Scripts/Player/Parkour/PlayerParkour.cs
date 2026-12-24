using Fusion;
using Pawntom.Enemy.Authoring;
using UnityEngine;

public enum ParkourMode : byte
{
    None = 0,
    WallCling = 1, // 벽면 접촉 체공(발톱으로 빈 벽에 붙음)
    BarHang = 2,   // 철봉에 매달림
    Mantle = 3,    // 벽 끝(턱)을 넘어 위로 올라섬
    Launch = 4,    // 벽 차기·철봉 도약 직후. 잠깐 공중 조작을 막아 도약 속도를 지킨다
    WallRun = 5,   // 옆벽 달리기: 달리다 뛰어 옆벽에 닿으면 정해진 시간 동안 벽을 따라 달린다
}

/// <summary>
/// 고양이 파쿠르. 기획서 1.3 의 Parkour 상태("벽면 접촉 체공")를 구현한다 — <b>전용 키가 없다</b>.
/// 고양이는 발톱이 있어서 지지대 없는 빈 벽도 탄다.
/// <list type="bullet">
/// <item>공중에서 벽 쪽으로 움직이다 닿으면 자동으로 벽에 붙는다. 붙을 때 누르던 이동 키는 한 번 떼야 하고,
///       그 뒤 WASD 로 오르내리고 옆으로 이동, 꼭대기에 닿으면 턱 위로 올라선다.</item>
/// <item>벽에서 Space: 벽을 보고 있으면 위로 짧게 도약(W 를 누르고 있으면 다시 붙는다) — 손 닿는 높이에 턱이 있으면 바로 올라선다.
///       옆이나 반대쪽을 보고 있으면 시선 방향으로 벽을 차고 떨어진다.</item>
/// <item>옆벽 달리기: 달리던 속도로 뛰어 옆(좌/우)에 벽을 두고 W 를 누르고 있으면 벽을 따라 달린다.
///       붙는 순간 높이가 멈추고 서서히 내려가며, <see cref="wallRunSeconds"/> 동안만 버티고 그 뒤에는 떨어진다.
///       도중에(또는 떨어진 직후 <see cref="wallRunCoyoteSeconds"/> 안에) Space 면 벽을 차고 반대쪽 위로 뛴다.
///       같은 벽은 착지 전까지 다시 타지 않는다(반대편 벽으로 이어 타기는 된다).</item>
/// <item>공중에서 손 근처에 <see cref="ParkourBar"/>(철봉)가 있으면 자동으로 매달린다. 철봉 바로 아래에 가만히 매달리고
///       (대롱대롱 흔들림은 애니메이션 몫 — Animator 의 ParkourMode = 2), A/D 옆 이동, Space 로 시선 방향 도약.</item>
/// </list>
/// <para>
/// 틱은 <see cref="PlayerController"/> 가 돌린다(<see cref="Simulate"/>). 상태는 전부 [Networked] 라 예측·재시뮬레이션에서 같은 결과가 나온다.
/// 붙어 있는 동안 <see cref="PlayerData.IsParkouring"/> 을 켜서 기존 스태미나 소모(ParkourStaminaCost, 초당 -10)를 그대로 쓴다. 벽·철봉 모두 같다.
/// </para>
/// </summary>
[RequireComponent(typeof(NetworkCharacterController))]
[RequireComponent(typeof(PlayerData))]
public class PlayerParkour : NetworkBehaviour
{
    [Header("Wall")]
    [Tooltip("탈 수 있는 벽 레이어")]
    [SerializeField] private LayerMask climbableLayers = ~0;

    [Tooltip("몸 반지름 바깥으로 이 거리(m) 안에 벽이 있으면 잡는다")]
    [SerializeField, Min(0f)] private float wallProbeDistance = 0.2f;

    [Tooltip("벽 법선의 y 가 이 값 이하일 때만 벽으로 본다(바닥·천장 제외)")]
    [SerializeField, Range(0f, 1f)] private float maxWallNormalY = 0.35f;

    [Tooltip("벽을 정면에서 이 각도(도) 안으로 보고 있어야 붙는다")]
    [SerializeField, Range(0f, 90f)] private float maxGrabAngle = 55f;

    [Tooltip("매달렸을 때 몸과 벽 사이 간격(m)")]
    [SerializeField, Min(0f)] private float wallGap = 0.02f;

    [Tooltip("이동 입력이 벽 쪽으로 이만큼(0~1) 향하고 있어야 붙는다. 벽 옆을 스쳐 뛸 때 멋대로 붙지 않게 한다")]
    [SerializeField, Range(0f, 1f)] private float grabInputThreshold = 0.3f;

    [SerializeField, Min(0f)] private float climbSpeed = 0.9f;

    [Tooltip("벽에 붙어 아무 입력 없이 가만히 있을 때 아래로 미끄러지는 속도(m/s). 옆벽 달리기보다 덜 미끄러지게 작게 둔다. 0 = 미끄러지지 않음")]
    [SerializeField, Min(0f)] private float wallSlideSpeed = 0.3f;
    [SerializeField, Min(0f)] private float wallStrafeSpeed = 0.9f;

    [Tooltip("놓거나 도약한 뒤 이 시간(초) 동안은 다시 잡지 않는다")]
    [SerializeField, Min(0f)] private float regrabCooldown = 0.2f;

    [Header("Wall Jump")]
    [Tooltip("벽 차기 높이(m)")]
    [SerializeField, Min(0f)] private float wallJumpHeight = 0.6f;

    [Tooltip("벽 차기 수평 속도(m/s)")]
    [SerializeField, Min(0f)] private float wallJumpSpeed = 2.5f;

    [Tooltip("벽을 보고 Space 를 눌렀을 때 위로 도약하는 높이(m)")]
    [SerializeField, Min(0f)] private float climbHopHeight = 0.45f;

    [Tooltip("도약 직후 이 시간(초) 동안 공중 조작을 막는다(조작이 도약 속도를 바로 덮어쓰지 않게)")]
    [SerializeField, Min(0f)] private float launchLockSeconds = 0.3f;

    [Tooltip("벽 차기·철봉 도약 포물선의 중력(m/s²). 일반 점프는 상승을 빠르게 바꿨지만(PlayerController) 파쿠르 도약 거리는\n" +
             "철봉 간격에 맞춰져 있어 예전 값(점프 0.9m·상승 0.38초 → 12.47)을 따로 유지한다")]
    [SerializeField, Min(0.1f)] private float launchGravity = 12.47f;

    [Tooltip("도약 중 낙하 중력 배율(launchGravity 기준)")]
    [SerializeField, Min(1f)] private float launchFallMultiplier = 2.5f;

    [Header("Wall Run (옆벽 달리기)")]
    [Tooltip("이 수평 속도(m/s) 이상으로 달리다 뛰어야 옆벽을 탄다. 걷기 1.3 · 달리기 3.2 사이")]
    [SerializeField, Min(0f)] private float wallRunMinSpeed = 2.4f;

    [Tooltip("옆벽을 타고 버티는 시간(초). 지나면 떨어진다")]
    [SerializeField, Min(0.05f)] private float wallRunSeconds = 1.2f;

    [Tooltip("벽을 따라 달리는 속도 하한(m/s). 들어올 때 속도가 더 빠르면 그 속도를 유지한다")]
    [SerializeField, Min(0f)] private float wallRunSpeed = 3.2f;

    [Tooltip("탈 때 올라가던 속도의 상한(m/s). 점프하며 붙으면 그 상승은 일반 중력으로 이어지고(점프 최고점까지), 그 뒤부터 서서히 내려간다.\n" +
             "떨어지던 중에 붙으면 0 에서 시작한다(Vholume: 점프해서 벽에 붙고, 타는 동안 높이가 조금씩 줄어든다)")]
    [SerializeField, Min(0f)] private float wallRunEntryLift = 7f;

    [Tooltip("옆벽을 타는 동안(최고점 이후) 내려가는 중력 배율(일반 중력 대비). 0 = 높이를 잃지 않고 수평으로 달린다")]
    [SerializeField, Range(0f, 1f)] private float wallRunGravityScale = 0f;

    [Tooltip("몸 반지름 바깥으로 이 거리(m) 안에 옆벽이 있으면 탄다. 정면 벽 잡기보다 넉넉하게 — 벽에 딱 붙어 달리지 않아도 되게")]
    [SerializeField, Min(0f)] private float wallRunProbeDistance = 0.6f;

    [Tooltip("이동 방향과 벽면이 이루는 각도(도)가 이보다 작아야 탄다(벽과 나란히 달려야 함)")]
    [SerializeField, Range(0f, 90f)] private float wallRunMaxAngle = 50f;

    [Tooltip("벽에서 떨어진(시간 끝·W 뗌·벽 끝) 직후 이 시간(초) 안에 Space 를 눌러도 벽 차기가 된다(Vholume 의 coyote time)")]
    [SerializeField, Min(0f)] private float wallRunCoyoteSeconds = 0.15f;

    [Tooltip("옆벽 차기 높이(m)")]
    [SerializeField, Min(0f)] private float wallRunJumpHeight = 0.7f;

    [Tooltip("옆벽 차기 때 벽 반대쪽으로 밀어내는 속도(m/s)")]
    [SerializeField, Min(0f)] private float wallRunJumpPush = 2.5f;

    [Header("Ledge")]
    [Tooltip("머리 위 이 높이(m)까지 올라설 턱을 찾는다")]
    [SerializeField, Min(0f)] private float ledgeSearchHeight = 0.6f;

    [Tooltip("올라서는 데 걸리는 시간(초)")]
    [SerializeField, Min(0.05f)] private float mantleSeconds = 0.45f;

    [Tooltip("턱을 넘을 때 턱 윗면보다 이만큼(m) 더 높이 튀어 올랐다가 내려앉는다")]
    [SerializeField, Min(0f)] private float mantleHopHeight = 0.2f;

    [Tooltip("턱 윗면 법선 y 가 이 값 이상이어야 올라선다")]
    [SerializeField, Range(0f, 1f)] private float minFloorNormalY = 0.7f;

    [Header("Bar")]
    [Tooltip("손(머리 위)과 철봉 사이 거리가 이 값(m) 이하면 잡는다")]
    [SerializeField, Min(0f)] private float barGrabRadius = 0.5f;

    // 너무 작으면 머리가 철봉 콜라이더에 바로 붙어 Space 도약이 철봉에 막혀 그냥 떨어진다.
    [Tooltip("팔을 뻗어 매달린 길이(m): 머리 꼭대기에서 철봉까지. 매달린 몸이 철봉에서 떨어진 거리 = 몸 절반 높이 + 이 값")]
    [SerializeField, Min(0f)] private float barHandReach = 0.35f;

    [SerializeField, Min(0f)] private float barShimmySpeed = 0.7f;

    [Tooltip("잡은 뒤 철봉 바로 아래로 몸이 끌려가는 속도(m/s)")]
    [SerializeField, Min(0f)] private float barSettleSpeed = 4f;

    [Tooltip("철봉에서 Space 도약 높이(m)")]
    [SerializeField, Min(0f)] private float barJumpHeight = 0.3f;

    [Tooltip("철봉에서 Space 도약 시 시선 방향 수평 속도(m/s)")]
    [SerializeField, Min(0f)] private float barJumpForwardSpeed = 2.5f;

    [Networked] public ParkourMode Mode { get; private set; }

    /// <summary>옆벽 달리기 중 벽이 있는 쪽. +1 = 오른쪽, -1 = 왼쪽, 0 = 옆벽을 타고 있지 않음. 연출(<see cref="WallRunTiltView"/>)용.</summary>
    public float WallRunSide => Mode != ParkourMode.WallRun ? 0f : (Vector3.Dot(transform.right, WallNormal) < 0f ? 1f : -1f);
    /// <summary>매달린 벽에서 바깥을 향하는 수평 방향. 벽에 붙어 있는 동안에만 뜻이 있다.</summary>
    [Networked] public Vector3 WallNormal { get; private set; }
    [Networked] private NetworkBool MoveLatched { get; set; } // true = 붙을 때 누르고 있던 이동 입력을 아직 떼지 않았다
    [Networked] private Vector3 BarCenter { get; set; }
    [Networked] private Vector3 BarAxis { get; set; }
    [Networked] private float BarHalfLength { get; set; }
    [Networked] private float BarOffset { get; set; }
    [Networked] private NetworkBool SkipLastBar { get; set; } // true = 방금 도약한 철봉(BarCenter)은 착지 전까지 다시 잡지 않는다
    [Networked] private Vector3 MantleFrom { get; set; }
    [Networked] private Vector3 MantleTo { get; set; }
    [Networked] private float MantleElapsed { get; set; }
    [Networked] private TickTimer LaunchTimer { get; set; }
    [Networked] private TickTimer RegrabTimer { get; set; }
    [Networked] private TickTimer WallRunTimer { get; set; }
    [Networked] private Vector3 WallRunDirection { get; set; } // 벽을 따라 달리는 수평 방향(단위 벡터)
    [Networked] private float WallRunCurrentSpeed { get; set; }
    [Networked] private Vector3 LastWallRunNormal { get; set; } // 착지 전까지 같은 벽은 다시 타지 않는다. zero = 없음
    [Networked] private TickTimer WallRunCoyoteTimer { get; set; } // 벽에서 막 떨어진 뒤 벽 차기를 받아 주는 시간

    private const float MantleRiseFraction = 0.6f;  // 이 비율까지 위로 튀어 오르고(최고점), 나머지 동안 턱 위로 내려앉는다
    private const float MantleForwardStart = 0.45f; // 이 비율부터 앞(턱 위)으로 넘어간다. 이때는 이미 턱 높이를 넘어 있다
    private const float MoveReleaseThreshold = 0.1f;
    private const float FacingWallDot = -0.5f; // 시선과 벽 법선의 내적이 이보다 작으면 "벽을 보고 있다"

    private NetworkCharacterController _ncc;
    private CharacterController _cc;
    private PlayerData _data;

    private readonly RaycastHit[] _hits = new RaycastHit[16];
    private readonly Collider[] _overlaps = new Collider[16];

    private void Awake()
    {
        _ncc = GetComponent<NetworkCharacterController>();
        _cc = GetComponent<CharacterController>();
        _data = GetComponent<PlayerData>();
    }

    /// <summary>
    /// 한 틱 진행. true 면 이번 틱 이동을 파쿠르가 처리했으니 PlayerController 의 일반 이동·점프를 건너뛴다.
    /// </summary>
    public bool Simulate(NetworkInputData input, NetworkButtons pressed)
    {
        // 씬 스위치(ParkourRules)로 꺼져 있으면 붙어 있던 상태도 풀고 일반 이동에 맡긴다.
        if (!ParkourRules.IsEnabled)
        {
            ResetState();
            return false;
        }

        bool jumpPressed = pressed.IsSet(InputButton.Jump);
        Vector2 move = Vector2.ClampMagnitude(input.Move, 1f);

        // 옆벽에서 막 떨어진 직후의 Space 도 벽 차기로 받아 준다.
        if (Mode == ParkourMode.None && jumpPressed && !_ncc.Grounded &&
            !WallRunCoyoteTimer.ExpiredOrNotRunning(Runner) && TryPayJump())
        {
            WallRunKick();
            return true;
        }

        if (Mode == ParkourMode.None || Mode == ParkourMode.Launch)
        {
            if (!TryGrab(move))
            {
                if (Mode == ParkourMode.Launch)
                {
                    TickLaunch();
                    return true;
                }

                return false;
            }

            jumpPressed = false; // 붙은 틱에 바로 튀어 나가지 않게
        }

        switch (Mode)
        {
            case ParkourMode.WallCling: TickWall(jumpPressed, move); break;
            case ParkourMode.BarHang: TickBar(jumpPressed, move); break;
            case ParkourMode.Mantle: TickMantle(); break;
            case ParkourMode.WallRun: TickWallRun(jumpPressed, move); break;
        }

        return true;
    }

    /// <summary>지금 벽을 붙잡을 힘이 있는가(스태미나·사망·씬 스위치).</summary>
    public bool CanCling
    {
        get { return ParkourRules.IsEnabled && CanHold(); }
    }

    /// <summary>
    /// 이미 벽 앞에 와 있는 몸을 벽에 붙인다(환풍구 아래). 붙잡을 힘이 없으면 붙지 않고 그대로 떨어진다.
    /// </summary>
    /// <param name="normal">벽에서 바깥을 향하는 수평 방향.</param>
    /// <param name="latchMove">true 면 누르고 있던 이동 키를 한 번 떼야 움직인다.</param>
    public bool ClingTo(Vector3 normal, bool latchMove)
    {
        if (!CanCling)
        {
            return false;
        }

        WallNormal = Flat(normal);
        MoveLatched = latchMove;
        Enter(ParkourMode.WallCling);
        _ncc.Velocity = Vector3.zero;
        return true;
    }

    /// <summary>사망·튜토리얼 리셋 등에서 파쿠르 상태를 즉시 끈다.</summary>
    public void ResetState()
    {
        if (Mode == ParkourMode.None)
        {
            return;
        }

        Mode = ParkourMode.None;
        LaunchTimer = TickTimer.None;
        _data.StopParkour();
    }

    // ───────────────────────── 잡기 ─────────────────────────

    private bool TryGrab(Vector2 move)
    {
        // 전용 키 없음: 공중에서 벽(또는 철봉)에 닿으면 붙는다.
        if (_ncc.Grounded)
        {
            SkipLastBar = false;
            LastWallRunNormal = Vector3.zero;
            WallRunCoyoteTimer = TickTimer.None;
            return false;
        }

        if (!RegrabTimer.ExpiredOrNotRunning(Runner) || !CanHold())
        {
            return false;
        }

        return TryGrabBarAtHands() || TryStartWallRun(move) || TryGrabWall(move);
    }

    private bool CanHold()
    {
        return !_data.IsDead && !_data.IsExhausted && _data.CurrentStamina > 0f;
    }

    private bool TryGrabWall(Vector2 move)
    {
        Vector3 forward = Flat(transform.forward);

        if (!ProbeWall(BodyCenter, forward, BodyRadius + wallProbeDistance, out RaycastHit hit))
        {
            return false;
        }

        Vector3 intoWall = -Flat(hit.normal);
        Vector3 moveDirection = transform.forward * move.y + transform.right * move.x;

        // 벽을 마주 보고, 벽 쪽으로 가려는 중일 때만 붙는다.
        if (Vector3.Angle(forward, intoWall) > maxGrabAngle ||
            Vector3.Dot(moveDirection, intoWall) < grabInputThreshold)
        {
            return false;
        }

        WallNormal = -intoWall;
        // 붙으려고 누른 W 가 그대로 "위로 오르기" 가 되지 않게, 한 번 뗐다가 다시 눌러야 벽에서 움직인다.
        MoveLatched = move.sqrMagnitude > MoveReleaseThreshold * MoveReleaseThreshold;
        Enter(ParkourMode.WallCling);
        _ncc.Velocity = Vector3.zero;
        return true;
    }

    private bool TryGrabBarAtHands()
    {
        Vector3 hands = BodyCenter + Vector3.up * HangLength;
        return TryFindBar(hands, out ParkourBar bar, out Vector3 point) && EnterBar(bar, point);
    }

    private bool TryFindBar(Vector3 from, out ParkourBar best, out Vector3 bestPoint)
    {
        best = null;
        bestPoint = default;
        float bestSqr = barGrabRadius * barGrabRadius;

        foreach (ParkourBar bar in ParkourBar.Active)
        {
            if (SkipLastBar && (bar.Center - BarCenter).sqrMagnitude < 1e-4f)
            {
                continue; // 방금 도약한 철봉에 도로 잡히지 않게
            }

            Vector3 point = bar.ClosestPoint(from);
            float sqr = (point - from).sqrMagnitude;

            if (sqr <= bestSqr)
            {
                best = bar;
                bestPoint = point;
                bestSqr = sqr;
            }
        }

        return best != null;
    }

    private bool EnterBar(ParkourBar bar, Vector3 point)
    {
        BarCenter = bar.Center;
        BarAxis = bar.Axis;
        BarHalfLength = bar.HalfLength;
        BarOffset = Vector3.Dot(point - bar.Center, bar.Axis);
        SkipLastBar = false;
        Enter(ParkourMode.BarHang);
        return true;
    }

    private void Enter(ParkourMode mode)
    {
        Mode = mode;
        LaunchTimer = TickTimer.None;
        _ncc.Grounded = false;

        if (Object.HasStateAuthority)
        {
            _data.TryStartParkour();
        }
    }

    // ───────────────────────── 벽 ─────────────────────────

    private void TickWall(bool jumpPressed, Vector2 move)
    {
        if (!CanHold())
        {
            Drop();
            return;
        }

        if (MoveLatched)
        {
            // 잠그는 까닭은 붙으려고 누른 W 가 그대로 오르기가 되기 때문이다. 내려가려는 S 는 잠그지 않는다 —
            // 막으면 S 를 누른 채 환풍구에서 나온 플레이어가 바닥에 닿을 때까지 몇 초를 벽에 걸려 있는다.
            if (move.sqrMagnitude < MoveReleaseThreshold * MoveReleaseThreshold || move.y < -MoveReleaseThreshold)
            {
                MoveLatched = false;
            }
            else
            {
                move = Vector2.zero;
            }
        }

        Vector3 before = transform.position;

        // 벽을 보고 Space: 손 닿는 높이에 턱이 있으면 위로 도약하는 대신 바로 올라선다.
        if (jumpPressed && Vector3.Dot(Flat(transform.forward), WallNormal) < FacingWallDot && TryStartMantle(WallNormal))
        {
            return;
        }

        if (jumpPressed && TryPayJump())
        {
            WallJump();
            return;
        }

        Vector3 normal = WallNormal;
        Vector3 right = Vector3.Cross(normal, Vector3.up).normalized; // 벽을 마주 봤을 때 오른쪽
        float side = Vector3.Dot(transform.right, right) >= 0f ? 1f : -1f; // 벽을 등지고 있어도 A/D 가 화면 기준이 되게
        // 아무 입력 없이 가만히 매달려 있으면 발톱이 조금씩 미끄러진다. A/D 로 옆으로 타는 중에는 미끄러지지 않는다.
        bool idle = move.sqrMagnitude < MoveReleaseThreshold * MoveReleaseThreshold;
        float vertical = idle ? -wallSlideSpeed : move.y * climbSpeed;
        Vector3 desired = Vector3.up * vertical + right * (move.x * side * wallStrafeSpeed);

        // 머리 높이에 벽이 없으면 꼭대기 → 위로 오르는 중이면 턱 넘기.
        if (move.y > 0f && !ProbeWall(HeadPoint, -normal, BodyRadius + wallProbeDistance, out _) && TryStartMantle(normal))
        {
            return;
        }

        // 발이 바닥에 닿으면 벽타기를 푼다(미끄러져 내려왔거나 S 로 내려왔거나).
        if ((_cc.Move(desired * Runner.DeltaTime) & CollisionFlags.Below) != 0)
        {
            Drop();
            _ncc.Grounded = true;
            return;
        }

        if (!ProbeWall(BodyCenter, -normal, BodyRadius + wallProbeDistance, out RaycastHit hit))
        {
            // 벽이 끝났다(옆 모서리·꼭대기를 지나침).
            if (!(move.y > 0f && TryStartMantle(normal)))
            {
                Drop();
            }

            return;
        }

        // 벽에 붙여 둔다(곡면·각진 벽도 따라가게 법선 갱신).
        normal = Flat(hit.normal);
        WallNormal = normal;
        _cc.Move(-normal * (hit.distance - (BodyRadius + wallGap)));

        _ncc.Velocity = (transform.position - before) * Runner.TickRate;
        _ncc.Grounded = false;
    }

    private void WallJump()
    {
        Vector3 normal = WallNormal;
        Vector3 look = Flat(transform.forward);
        Vector3 velocity;

        if (Vector3.Dot(look, normal) < FacingWallDot)
        {
            // 벽을 보고 있다 → 벽을 짚고 위로 도약. W 를 누르고 있으면 다시 붙는다.
            velocity = normal * (wallJumpSpeed * 0.1f) + Vector3.up * JumpSpeed(climbHopHeight);
        }
        else
        {
            // 옆이나 반대쪽을 보고 있다 → 벽을 차고 시선 방향으로. 벽과 나란히 보고 있어도 벽에서 떨어지게 법선 성분을 섞는다.
            velocity = Flat(look + normal * 0.5f) * wallJumpSpeed + Vector3.up * JumpSpeed(wallJumpHeight);
        }

        Launch(velocity, false);
    }

    private bool TryStartMantle(Vector3 normal)
    {
        Vector3 forward = -normal;
        float radius = BodyRadius;
        Vector3 top = BodyCenter + Vector3.up * BodyHalfHeight;
        Vector3 origin = top + Vector3.up * ledgeSearchHeight + forward * (radius * 2f + wallProbeDistance);

        if (!Physics.Raycast(origin, Vector3.down, out RaycastHit floor, ledgeSearchHeight + BodyHalfHeight * 2f,
                climbableLayers, QueryTriggerInteraction.Ignore) ||
            floor.normal.y < minFloorNormalY ||
            !IsValidSurface(floor.collider, floor.rigidbody))
        {
            return false;
        }

        Vector3 pivotFromCenter = transform.position - BodyCenter;
        Vector3 targetCenter = floor.point + Vector3.up * (BodyHalfHeight + 0.01f);

        if (IsCapsuleBlocked(targetCenter, false))
        {
            return false;
        }

        MantleFrom = transform.position;
        MantleTo = targetCenter + pivotFromCenter;
        MantleElapsed = 0f;
        Mode = ParkourMode.Mantle;
        return true;
    }

    private void TickMantle()
    {
        MantleElapsed += Runner.DeltaTime;
        float t = Mathf.Clamp01(MantleElapsed / mantleSeconds);

        // 점프하듯 위로 튀어 올라(감속하며 최고점) 턱보다 살짝 높이 뜬 뒤, 앞으로 넘어가며 턱 위에 내려앉는다.
        Vector3 from = MantleFrom;
        Vector3 to = MantleTo;
        float peak = to.y + mantleHopHeight;
        float y;

        if (t < MantleRiseFraction)
        {
            float u = 1f - t / MantleRiseFraction;
            y = Mathf.Lerp(from.y, peak, 1f - u * u); // 상승: 처음 빠르고 위에서 느려진다
        }
        else
        {
            float v = (t - MantleRiseFraction) / (1f - MantleRiseFraction);
            y = Mathf.Lerp(peak, to.y, v * v); // 하강: 최고점에서 천천히 시작해 빨라진다
        }

        float over = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - MantleForwardStart) / (1f - MantleForwardStart)));
        Vector3 target = new Vector3(
            Mathf.Lerp(from.x, to.x, over),
            y,
            Mathf.Lerp(from.z, to.z, over));

        Vector3 before = transform.position;
        SetPosition(target);
        _ncc.Velocity = (target - before) * Runner.TickRate;

        if (t >= 1f)
        {
            ResetState();
            _ncc.Velocity = Vector3.zero;
            _ncc.Grounded = true;
        }
    }

    // ───────────────────────── 옆벽 달리기 ─────────────────────────

    private bool TryStartWallRun(Vector2 move)
    {
        // 앞으로(W) 달리는 중이어야 한다. 제자리에서 뛰거나 옆·뒤로 움직일 때는 타지 않는다.
        if (move.y <= 0.5f)
        {
            return false;
        }

        Vector3 velocity = _ncc.Velocity;
        Vector3 horizontal = new Vector3(velocity.x, 0f, velocity.z);
        float speed = horizontal.magnitude;

        if (speed < wallRunMinSpeed)
        {
            return false;
        }

        float reach = BodyRadius + wallRunProbeDistance;

        if (!ProbeWall(BodyCenter, transform.right, reach, out RaycastHit hit) &&
            !ProbeWall(BodyCenter, -transform.right, reach, out hit))
        {
            return false;
        }

        Vector3 normal = Flat(hit.normal);

        if (LastWallRunNormal != Vector3.zero && Vector3.Dot(normal, LastWallRunNormal) > 0.9f)
        {
            return false; // 방금 탔던 벽
        }

        // 벽과 나란히 달리고 있어야 한다(정면으로 들이받는 건 정면 벽 오르기 몫).
        Vector3 along = Vector3.ProjectOnPlane(horizontal, normal);

        if (along.sqrMagnitude < 1e-4f || Vector3.Angle(horizontal, along) > wallRunMaxAngle)
        {
            return false;
        }

        WallNormal = normal;
        WallRunDirection = along.normalized;
        WallRunCurrentSpeed = Mathf.Max(speed, wallRunSpeed);
        WallRunTimer = TickTimer.CreateFromSeconds(Runner, wallRunSeconds);
        LastWallRunNormal = normal;
        Enter(ParkourMode.WallRun);

        _ncc.Velocity = WallRunDirection * WallRunCurrentSpeed + Vector3.up * Mathf.Clamp(velocity.y, 0f, wallRunEntryLift);
        _ncc.Grounded = false;
        return true;
    }

    private void TickWallRun(bool jumpPressed, Vector2 move)
    {
        if (!CanHold())
        {
            EndWallRun();
            return;
        }

        Vector3 normal = WallNormal;

        if (jumpPressed && TryPayJump())
        {
            WallRunKick();
            return;
        }

        // 시간이 다 됐거나 W 를 뗐으면 벽에서 떨어진다.
        if (WallRunTimer.ExpiredOrNotRunning(Runner) || move.y <= 0.1f)
        {
            EndWallRun();
            return;
        }

        float dt = Runner.DeltaTime;
        Vector3 velocity = WallRunDirection * WallRunCurrentSpeed;
        // 올라가는 동안은 일반 중력(점프 최고점까지만), 내려가기 시작하면 약한 중력으로 서서히 높이를 잃는다.
        float vertical = _ncc.Velocity.y;
        vertical -= Mathf.Abs(_ncc.gravity) * (vertical > 0f ? 1f : wallRunGravityScale) * dt;
        velocity.y = vertical;

        Vector3 before = transform.position;
        _cc.Move(velocity * dt);

        if (_cc.isGrounded)
        {
            // 벽을 타다 바닥에 내려섰다.
            ResetState();
            _ncc.Velocity = (transform.position - before) * Runner.TickRate;
            _ncc.Grounded = true;
            return;
        }

        if (!ProbeWall(BodyCenter, -normal, BodyRadius + wallRunProbeDistance + 0.1f, out RaycastHit hit))
        {
            // 벽이 끝났다 → 달리던 속도 그대로 날아간다.
            _ncc.Velocity = (transform.position - before) * Runner.TickRate;
            EndWallRun();
            return;
        }

        // 벽에 붙여 두고, 휘거나 꺾인 벽도 따라가게 방향을 갱신한다.
        normal = Flat(hit.normal);
        WallNormal = normal;
        _cc.Move(-normal * (hit.distance - (BodyRadius + wallGap)));

        Vector3 along = Vector3.ProjectOnPlane(WallRunDirection, normal);

        if (along.sqrMagnitude > 1e-4f)
        {
            WallRunDirection = along.normalized;
        }

        Vector3 moved = (transform.position - before) * Runner.TickRate;
        moved.y = vertical; // 벽 쪽 보정 이동이 세로 속도를 흔들지 않게
        _ncc.Velocity = moved;
        _ncc.Grounded = false;
    }

    /// <summary>벽을 차고 달리던 방향 + 벽 반대쪽 위로 뛴다.</summary>
    private void WallRunKick()
    {
        Vector3 kick = WallRunDirection * WallRunCurrentSpeed + WallNormal * wallRunJumpPush +
                       Vector3.up * JumpSpeed(wallRunJumpHeight);
        WallRunCoyoteTimer = TickTimer.None;
        Launch(kick, false);
    }

    /// <summary>옆벽에서 떨어진다. 수평 속도는 남겨 자연스럽게 포물선으로 떨어지게 한다.</summary>
    private void EndWallRun()
    {
        Vector3 velocity = _ncc.Velocity;
        ResetState();
        WallRunTimer = TickTimer.None;
        WallRunCoyoteTimer = TickTimer.CreateFromSeconds(Runner, wallRunCoyoteSeconds);
        RegrabTimer = TickTimer.CreateFromSeconds(Runner, regrabCooldown);
        _ncc.Velocity = new Vector3(velocity.x, Mathf.Min(velocity.y, 0f), velocity.z);
    }

    // ───────────────────────── 철봉 ─────────────────────────

    private void TickBar(bool jumpPressed, Vector2 move)
    {
        if (!CanHold())
        {
            Drop();
            return;
        }

        if (jumpPressed && TryPayJump())
        {
            SkipLastBar = true;
            // 공중 조작(제동)이 끼어들면 다음 철봉에 못 닿는다. 착지·잡기 전까지 포물선을 유지한다.
            Launch(Vector3.up * JumpSpeed(barJumpHeight) + Flat(transform.forward) * barJumpForwardSpeed, true);
            return;
        }

        Vector3 axis = BarAxis;
        float dt = Runner.DeltaTime;

        // A/D: 철봉을 따라 옆으로.
        float side = Vector3.Dot(transform.right, axis) >= 0f ? 1f : -1f;
        BarOffset = Mathf.Clamp(BarOffset + move.x * side * barShimmySpeed * dt, -BarHalfLength, BarHalfLength);

        // 철봉 바로 아래에 매달린다. 잡은 직후에는 순간이동하지 않게 일정 속도로 끌려간다.
        Vector3 pivotFromCenter = transform.position - BodyCenter;
        Vector3 hangCenter = BarCenter + axis * BarOffset + Vector3.down * HangLength;
        Vector3 targetCenter = Vector3.MoveTowards(BodyCenter, hangCenter, barSettleSpeed * dt);

        if (IsCapsuleBlocked(targetCenter, true))
        {
            // 매달릴 자리가 막혀 있다(철봉 아래가 벽 등).
            Drop();
            return;
        }

        Vector3 before = transform.position;
        Vector3 target = targetCenter + pivotFromCenter;
        SetPosition(target);
        _ncc.Velocity = (target - before) * Runner.TickRate;
        _ncc.Grounded = false;
    }

    // ───────────────────────── 도약 / 놓기 ─────────────────────────

    /// <param name="untilLanding">true 면 착지하거나 다른 것을 잡을 때까지 포물선 그대로 날아간다(철봉 도약).
    /// false 면 launchLockSeconds 뒤 공중 조작이 돌아온다(벽 차기).</param>
    private void Launch(Vector3 velocity, bool untilLanding)
    {
        ResetState();
        Mode = ParkourMode.Launch;
        LaunchTimer = untilLanding ? TickTimer.None : TickTimer.CreateFromSeconds(Runner, launchLockSeconds);
        RegrabTimer = TickTimer.CreateFromSeconds(Runner, regrabCooldown);
        _ncc.Velocity = velocity;
        _ncc.Grounded = false;
    }

    private void Drop()
    {
        ResetState();
        RegrabTimer = TickTimer.CreateFromSeconds(Runner, regrabCooldown);
        _ncc.Velocity = Vector3.zero;
    }

    private void TickLaunch()
    {
        float dt = Runner.DeltaTime;
        Vector3 velocity = _ncc.Velocity;
        velocity.y -= launchGravity * (velocity.y > 0f ? 1f : launchFallMultiplier) * dt;

        Vector3 before = transform.position;
        _cc.Move(velocity * dt);
        _ncc.Velocity = (transform.position - before) * Runner.TickRate;
        _ncc.Grounded = _cc.isGrounded;

        if (_ncc.Grounded || LaunchTimer.Expired(Runner))
        {
            Mode = ParkourMode.None;
            LaunchTimer = TickTimer.None;
        }
    }

    /// <summary>점프와 같은 스태미나 규칙. 예측 쪽은 검사만, 상태 권한 쪽이 실제로 깎는다.</summary>
    private bool TryPayJump()
    {
        if (_data.IsExhausted || !_data.HasStamina(_data.JumpStaminaCost))
        {
            return false;
        }

        // 비용이 0 이면(점프 무소모) 깎지 않는다. TryConsumeStamina 는 0 을 실패로 돌려준다.
        return _data.JumpStaminaCost <= 0f || !Object.HasStateAuthority || _data.TryConsumeStamina(_data.JumpStaminaCost);
    }

    private float JumpSpeed(float height)
    {
        return Mathf.Sqrt(2f * launchGravity * height);
    }

    // ───────────────────────── 판정 도우미 ─────────────────────────

    private float Scale => transform.lossyScale.y;
    private float BodyRadius => _cc.radius * transform.lossyScale.x;
    private float BodyHalfHeight => _cc.height * Scale * 0.5f;
    private Vector3 BodyCenter => transform.TransformPoint(_cc.center);
    private Vector3 HeadPoint => BodyCenter + Vector3.up * (BodyHalfHeight - BodyRadius * 0.5f);
    private float HangLength => BodyHalfHeight + barHandReach;

    private static Vector3 Flat(Vector3 v)
    {
        v.y = 0f;
        return v.sqrMagnitude > 1e-6f ? v.normalized : Vector3.forward;
    }

    private bool ProbeWall(Vector3 origin, Vector3 direction, float distance, out RaycastHit best)
    {
        best = default;
        int count = Physics.RaycastNonAlloc(origin, direction, _hits, distance, climbableLayers, QueryTriggerInteraction.Ignore);
        float bestDistance = float.MaxValue;
        bool found = false;

        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = _hits[i];

            if (hit.distance >= bestDistance ||
                Mathf.Abs(hit.normal.y) > maxWallNormalY ||
                !IsValidSurface(hit.collider, hit.rigidbody))
            {
                continue;
            }

            best = hit;
            bestDistance = hit.distance;
            found = true;
        }

        return found;
    }

    /// <summary>나·다른 플레이어·적·굴러다니는 물체·철봉·환풍구 덕트는 붙는 벽이 아니다(덕트 아래 벽은 탈 수 있다).</summary>
    private bool IsValidSurface(Collider collider, Rigidbody body)
    {
        if (collider.transform.IsChildOf(transform) ||
            collider.GetComponentInParent<PlayerController>() != null ||
            collider.GetComponentInParent<EnemyAgent>() != null ||
            collider.GetComponentInParent<ParkourBar>() != null ||
            collider.GetComponentInParent<VentDuct>() != null)
        {
            return false;
        }

        return body == null || body.isKinematic;
    }

    private bool IsCapsuleBlocked(Vector3 center, bool ignoreBars)
    {
        float radius = BodyRadius * 0.9f;
        Vector3 offset = Vector3.up * Mathf.Max(0f, BodyHalfHeight - BodyRadius);
        int count = Physics.OverlapCapsuleNonAlloc(center + offset, center - offset, radius, _overlaps,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);

        for (int i = 0; i < count; i++)
        {
            Collider other = _overlaps[i];

            if (other.transform.IsChildOf(transform) ||
                other.GetComponentInParent<PlayerController>() != null ||
                (ignoreBars && other.GetComponentInParent<ParkourBar>() != null))
            {
                continue;
            }

            return true;
        }

        return false;
    }

    private void SetPosition(Vector3 position)
    {
        // CharacterController 가 켜져 있으면 transform 직접 대입이 덮어써진다.
        _cc.enabled = false;
        transform.position = position;
        _cc.enabled = true;
    }
}
