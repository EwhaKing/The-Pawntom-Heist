using System;
using System.Collections.Generic;
using UnityEngine;

namespace Pawntom.Enemy.Core
{
    /// <summary>
    /// K-9 상태 머신의 본체.
    /// <para>
    /// 책임은 하나다 — <b>상태 전환을 결정하는 것</b>.
    /// 이동은 <see cref="IEnemyMotor"/>, 감지는 <see cref="IEnemyPerceptionSource"/>,
    /// 하울링은 <see cref="IEnemyAlertChannel"/> 에 위임한다(SRP).
    /// </para>
    /// <para>
    /// 엔진 타입에 의존하지 않으므로 에디터 모드 테스트에서 그대로 검증된다.
    /// </para>
    /// </summary>
    public sealed class EnemyBrain
    {
        private readonly EnemySettings _settings;
        private readonly IEnemyMotor _motor;
        private readonly IReadOnlyList<IEnemyPerceptionSource> _sources;
        private readonly IEnemyAlertChannel _alert;

        // 시야를 놓친 직후의 짧은 유예 동안만 읽는 대상 좌표 통로. null 이면 마지막으로 본 좌표만 쓴다.
        private readonly IEnemyTargetTracker _tracker;

        // 순찰 경로 순회. 생성자에서 한 번만 만든다 — Tick 안에서 만들면 GC 할당이 생긴다.
        private readonly EnemyPatrolCursor _patrol = new EnemyPatrolCursor();

        // 조사 배회. 지점 제공자(요구 4)를 안에 들고 있다 — 제공자가 null 이면 배회하지 않는다.
        private readonly EnemyWanderCursor _wanderCursor;

        private EnemyState _state = EnemyState.Patrol;

        // 연출용 조사 덮어쓰기(SetInvestigateOverride). 꺼져 있으면 설정값 그대로다.
        private bool _hasInvestigateOverride;
        private float _investigateSpeedScale = 1f;
        private float _investigateWanderRadius;

        // 덮어쓰기 중 간접 단서(털 흔적)를 무시한다. 시야·접촉은 그대로 반응한다.
        private bool _ignoreTraces;
        private float _overrideSpreadRadius;
        private Vector3 _target;
        private bool _hasTarget;

        private float _noDetectionTimer;

        // 경계 진입 이후의 경과 시간 전체. 경계 유지 게이트와 조사 전환 게이트가 함께 읽는다.
        private float _alertTimer;
        private float _lostSightTimer;
        private Vector3 _lastContactPoint;

        // Alert 중에 받은 소집 좌표. 소비만 해 두었다가 전환 7 의 목표로 쓴다(TASK-003 5.2).
        private Vector3 _pendingSummon;
        private bool _hasPendingSummon;

        // 틱마다 재사용한다. 새로 만들지 않으므로 힙 할당이 없다.
        private EnemyPerceptionSnapshot _snapshot;

        // 시야의 잔상. 생성자에서 한 번만 만든다 — Tick 안에서 만들면 GC 할당이 생긴다.
        private readonly EnemySightMemory _sight = new EnemySightMemory();

        // 하울링 이후의 경과 시계. 마찬가지로 생성자에서 한 번만 만든다.
        private readonly EnemyHowlClock _howl = new EnemyHowlClock();

        // 감지했을 때 어느 상태로 넘어갈지 정하는 규칙. 생성자에서 한 번 받는다 —
        // 틱마다 조회만 하므로 GC 할당이 없다. null 이 들어오면 K-9 기본 정책으로 채운다.
        private readonly IEnemyEngagementPolicy _engagement;

        // 출입 금지 구역(본부). null 이면 제한 없음.
        private IEnemySafeZone _safeZone;

        // 난수. 주입하지 않으면 편차가 0 이라 결과가 늘 같다.
        private IEnemyRandom _random = NeutralEnemyRandom.Instance;

        // 순찰·조사 이동이 막혔는지, 멈춘 자리에서 어디를 볼지. 생성자에서 한 번만 만든다.
        private readonly EnemyStallDetector _stall = new EnemyStallDetector();
        private readonly EnemyLookAround _look = new EnemyLookAround();

        // 이번 웨이포인트의 대기 시간 편차(초).
        private float _patrolWaitOffset;

        // 막혔는데 다음 지점도 고르지 못해 선 상태. 이동 담당은 "도착"이라고 하지 않으므로 따로 기억한다.
        private bool _searchHolding;

        // 갈 수 없어 포기한 흔적. 같은 흔적이 계속 보고되는 동안 다시 끌려가지 않는다.
        // 조사 포기 시간(기본 20초)보다 길어야 한다 — 짧으면 순찰로 돌아가기 전에 같은 흔적이 무감지 타이머를 다시 되돌린다.
        private const float AbandonedTraceIgnoreSeconds = 30f;
        private const float SamePointDistance = 0.1f;
        private float _abandonedTraceTimer;
        private Vector3 _abandonedTrace;

        // 추격 -------------------------------------------------------------
        // 대상에 대해 마지막으로 직접 확인한 좌표와 그때의 이동 방향. 추정 지점은 여기에 섞지 않는다.
        private Vector3 _lastKnown;
        private readonly EnemyTargetMotion _motion = new EnemyTargetMotion();

        // 유예가 끝나 추정 지점으로 달리는 중인가.
        private bool _predicting;

        // 지금 목적지에 곱게 서야 하는가(추정 지점·닿을 수 없는 대상 앞). 대상을 직접 쫓을 때는 끈다.
        private bool _chaseBraking;

        // 도달 판정은 경로 계산이라 비싸다. 이 간격으로만 다시 묻고 사이에는 직전 답을 쓴다.
        private const float ReachCheckIntervalSeconds = 0.25f;
        private float _reachTimer;
        private bool _reachable = true;
        private Vector3 _nearestReachable;

        // "닿을 수 없음"은 연속으로 이만큼 확인돼야 믿는다. 경계선에 선 대상 때문에 추격과 지켜보기가 번갈아 나오지 않게.
        private const int UnreachableConfirmCount = 2;
        private int _unreachableStreak;

        // 추격에 막 들어가 아직 한 번도 묻지 않았는가. 첫 답은 그대로 믿는다.
        private bool _reachUnknown = true;

        // 닿을 수 없는 대상을 가장 가까운 지점에서 지켜보는 중인가.
        private const float BlockedRepositionDistance = 1f;
        private bool _blocked;
        private Vector3 _blockedPoint;
        private float _blockedTimer;
        private float _watchTimer;

        // 지켜보다 포기한 뒤에는, 대상이 여전히 닿을 수 없는 곳에 보이는 동안 다시 반응하지 않는다.
        // 이것이 없으면 수색에 들어가자마자 같은 시야로 추격이 다시 시작돼 끝없이 되풀이된다.
        private const float UnreachableForgetSeconds = 10f;
        private bool _ignoreUnreachableSight;
        private float _unreachableForgetTimer;

        /// <summary>
        /// 난수를 주입한다(대기 시간 편차·두리번거림). null 이면 편차 없는 기본값으로 되돌린다.
        /// 생성자를 늘리지 않으려고 설정자로 둔다.
        /// </summary>
        public void SetRandom(IEnemyRandom random)
        {
            _random = random ?? NeutralEnemyRandom.Instance;
        }

        /// <param name="settings">수치 설정. null 이면 예외.</param>
        /// <param name="motor">이동 담당. null 이면 예외.</param>
        /// <param name="sources">감지 소스 목록. null 이면 감지가 없는 것으로 다룬다.</param>
        /// <param name="alert">하울링 통로. null 이면 송수신이 없는 것으로 다룬다.</param>
        public EnemyBrain(
            EnemySettings settings,
            IEnemyMotor motor,
            IReadOnlyList<IEnemyPerceptionSource> sources,
            IEnemyAlertChannel alert)
            : this(settings, motor, sources, alert, null, null)
        {
        }

        /// <param name="settings">수치 설정. null 이면 예외.</param>
        /// <param name="motor">이동 담당. null 이면 예외.</param>
        /// <param name="sources">감지 소스 목록. null 이면 감지가 없는 것으로 다룬다.</param>
        /// <param name="alert">하울링 통로. null 이면 송수신이 없는 것으로 다룬다.</param>
        /// <param name="tracker">시야를 놓친 직후의 유예 동안 쓰는 좌표 제공자. null 이면 마지막으로 본 좌표만 쓴다.</param>
        /// <param name="wander">조사 배회 지점 제공자. null 이면 배회하지 않고 제자리에 선다.</param>
        public EnemyBrain(
            EnemySettings settings,
            IEnemyMotor motor,
            IReadOnlyList<IEnemyPerceptionSource> sources,
            IEnemyAlertChannel alert,
            IEnemyTargetTracker tracker,
            IEnemyWanderPointProvider wander)
            : this(settings, motor, sources, alert, tracker, wander, null)
        {
        }

        /// <param name="settings">수치 설정. null 이면 예외.</param>
        /// <param name="motor">이동 담당. null 이면 예외.</param>
        /// <param name="sources">감지 소스 목록. null 이면 감지가 없는 것으로 다룬다.</param>
        /// <param name="alert">하울링 통로. null 이면 송수신이 없는 것으로 다룬다.</param>
        /// <param name="tracker">시야를 놓친 직후의 유예 동안 쓰는 좌표 제공자. null 이면 마지막으로 본 좌표만 쓴다.</param>
        /// <param name="wander">조사 배회 지점 제공자. null 이면 배회하지 않고 제자리에 선다.</param>
        /// <param name="engagement">
        /// 감지 시 전이 규칙. null 이면 <see cref="HowlingEngagementPolicy"/>(K-9 기본)를 쓴다.
        /// 기본값의 정본은 여기 한 곳뿐이다.
        /// </param>
        public EnemyBrain(
            EnemySettings settings,
            IEnemyMotor motor,
            IReadOnlyList<IEnemyPerceptionSource> sources,
            IEnemyAlertChannel alert,
            IEnemyTargetTracker tracker,
            IEnemyWanderPointProvider wander,
            IEnemyEngagementPolicy engagement)
        {
            if (settings == null)
            {
                throw new ArgumentNullException("settings");
            }

            if (motor == null)
            {
                throw new ArgumentNullException("motor");
            }

            _settings = settings;
            _motor = motor;
            _sources = sources;
            _alert = alert;
            _tracker = tracker;
            _wanderCursor = new EnemyWanderCursor(wander);
            _engagement = engagement ?? new HowlingEngagementPolicy();
        }

        // 털 흔적(발자국)을 새로 알아챈 횟수. 화면 연출(느낌표·깡충)이 이 숫자가 늘었는지로 알아챈 순간을 안다.
        // 같은 자취를 따라가는 동안 매 틱 늘지 않도록 짧은 쿨다운을 둔다.
        private const float TraceNoticeCooldownSeconds = 3f;
        private float _traceNoticeCooldown;

        /// <summary>발자국을 알아챈 누적 횟수(연출용). 상태 판단에는 쓰지 않는다.</summary>
        public int TraceNoticeCount { get; private set; }

        /// <summary>플레이어를 직접 발견(순찰·조사 중에 경계·추격으로 넘어감)한 누적 횟수(연출용).</summary>
        public int SpotNoticeCount { get; private set; }

        private void NoteSpottedFrom(EnemyState previous)
        {
            if (previous == EnemyState.Patrol || previous == EnemyState.Investigate)
            {
                SpotNoticeCount++;
            }
        }

        private void NoteTraceNoticed()
        {
            if (_traceNoticeCooldown > 0f)
            {
                return;
            }

            TraceNoticeCount++;
            _traceNoticeCooldown = TraceNoticeCooldownSeconds;
        }

        /// <summary>현재 상태.</summary>
        public EnemyState State
        {
            get { return _state; }
        }

        /// <summary>현재 이동 목표. 목표가 없으면 null.</summary>
        public Vector3? CurrentTarget
        {
            get
            {
                if (!_hasTarget)
                {
                    return null;
                }

                return _target;
            }
        }

        /// <summary>현재 향하고 있는 웨이포인트 번호. 경로가 없으면 0.</summary>
        public int WaypointIndex
        {
            get { return _patrol.WaypointIndex; }
        }

        /// <summary>
        /// 순찰 경로를 지정한다. 씬의 개체마다 다른 경로를 넣을 수 있다.
        /// 웨이포인트가 0개면 순찰 상태에서 제자리 대기한다.
        /// </summary>
        /// <summary>
        /// 출입 금지 구역을 지정한다. 이 안을 가리키는 감지 단서와 추적 좌표는 없는 것으로 다룬다 —
        /// 대상이 구역에 들어가면 시야를 잃은 것과 같아져, 마지막으로 본 바깥 지점까지 쫓다가 Investigate 로 넘어간다.
        /// null 이면 제한 없음. 생성자를 늘리지 않으려고 설정자로 둔다(기존 호출·테스트 무변경).
        /// </summary>
        public void SetSafeZone(IEnemySafeZone safeZone)
        {
            _safeZone = safeZone;
        }

        /// <summary>
        /// 연출이 조사(Investigate) 동작을 잠시 바꿔 쓴다 — 조사 속도 배율과 배회 반경.
        /// <para>
        /// 수치 설정(<see cref="EnemySettings"/>)은 건드리지 않고 두뇌 안에서만 덮어쓴다.
        /// <paramref name="summonSpreadRadius"/> 는 소집 좌표를 흩는 반경(설정값이 크면 지정한 지점에서 멀리 흩어진다).
        /// <paramref name="ignoreTraces"/> 가 켜지면 털 흔적 같은 간접 단서를 따라가지 않는다(시야·접촉 반응은 그대로).
        /// 속도는 추격 속도를 넘지 않게 제한한다. <see cref="ClearInvestigateOverride"/> 로 원래대로 돌아간다.
        /// 아무도 부르지 않으면 기존 동작과 완전히 같다.
        /// </para>
        /// </summary>
        public void SetInvestigateOverride(float speedScale, float wanderRadius, float summonSpreadRadius, bool ignoreTraces)
        {
            _investigateSpeedScale = Mathf.Max(0.1f, speedScale);
            _investigateWanderRadius = Mathf.Max(0f, wanderRadius);
            _overrideSpreadRadius = Mathf.Max(0f, summonSpreadRadius);
            _ignoreTraces = ignoreTraces;
            _hasInvestigateOverride = true;
        }

        /// <summary>조사 덮어쓰기를 풀고 설정값으로 되돌린다.</summary>
        public void ClearInvestigateOverride()
        {
            _hasInvestigateOverride = false;
            _investigateSpeedScale = 1f;
            _ignoreTraces = false;
        }

        /// <summary>
        /// 적을 시작 상태로 되돌린다 — 조사 덮어쓰기를 풀고, 순찰 상태로, 경로의 0번 지점부터 다시 돈다.
        /// 시야 잔상·경계 대기·밀린 소집도 지운다. 연출(사망 후 미션 되돌리기)에서만 부르며, 부르지 않으면 기존 동작과 같다.
        /// 위치는 옮기지 않는다(옮기는 일은 호출하는 쪽의 몫).
        /// </summary>
        public void ResetToPatrolStart()
        {
            ClearInvestigateOverride();
            _hasPendingSummon = false;
            _alertTimer = 0f;
            _noDetectionTimer = 0f;
            _abandonedTraceTimer = 0f;
            _ignoreUnreachableSight = false;
            _motor.Stop();
            _patrol.Restart();
            EnterPatrol();
        }

        private float InvestigateSpeedNow()
        {
            float speed = _settings.Movement.InvestigateSpeed;
            if (!_hasInvestigateOverride)
            {
                return speed;
            }

            return Mathf.Max(speed, Mathf.Min(speed * _investigateSpeedScale, _settings.Movement.ChaseSpeed));
        }

        private float InvestigateWanderRadiusNow()
        {
            return _hasInvestigateOverride ? _investigateWanderRadius : _settings.Investigate.WanderRadius;
        }

        public void SetPatrolRoute(IReadOnlyList<Vector3> waypoints, bool loop)
        {
            _patrol.SetRoute(waypoints, loop);
        }

        /// <summary>
        /// 시간을 진행시킨다. 이번 호출에서 상태가 바뀌었으면 true.
        /// <para>한 번의 호출에서 상태 전환은 최대 한 번만 일어난다.</para>
        /// </summary>
        public bool Tick(float deltaTime)
        {
            // 0 이하의 시간에서는 아무 것도 판단하지 않는다.
            if (deltaTime <= 0f)
            {
                return false;
            }

            if (_traceNoticeCooldown > 0f)
            {
                _traceNoticeCooldown -= deltaTime;
            }

            if (_abandonedTraceTimer > 0f)
            {
                _abandonedTraceTimer -= deltaTime;
            }

            Perceive(deltaTime);

            // 하울링 이후의 경과 시간은 상태와 무관하게 흐른다. 상태 분기보다 먼저 누적한다.
            // 이 틱에 새로 하울링하면 아래 EnterAlert 가 다시 0 으로 되돌린다.
            _howl.Tick(deltaTime);

            switch (_state)
            {
                case EnemyState.Patrol:
                    return TickPatrol(deltaTime);

                case EnemyState.Investigate:
                    return TickInvestigate(deltaTime);

                case EnemyState.Alert:
                    return TickAlert(deltaTime);

                case EnemyState.Chase:
                    return TickChase(deltaTime);

                default:
                    return false;
            }
        }

        /// <summary>
        /// 모든 감지 소스를 훑어 이번 틱의 단서를 모은다.
        /// 소스가 몇 개든, 어떤 구현이든 이 반복문은 바뀌지 않는다(OCP).
        /// <para>
        /// 스냅샷을 다 채운 뒤 시야 기억을 한 번 굴린다. 호출부는 <see cref="Tick"/> 하나뿐이라
        /// 기억이 한 틱에 두 번 흐를 여지가 없다.
        /// </para>
        /// </summary>
        private bool IsInSafeZone(Vector3 point)
        {
            return _safeZone != null && _safeZone.Contains(point);
        }

        private void Perceive(float deltaTime)
        {
            _snapshot.Clear();

            // foreach 를 쓰면 열거자 할당이 생기므로 인덱스로 돈다.
            int count = _sources == null ? 0 : _sources.Count;
            for (int i = 0; i < count; i++)
            {
                IEnemyPerceptionSource source = _sources[i];
                if (source == null)
                {
                    continue;
                }

                EnemyDetection detection;
                if (source.TryDetect(out detection) && !IsInSafeZone(detection.Position))
                {
                    _snapshot.Add(detection);
                }
            }

            if (_snapshot.HasContact)
            {
                _lastContactPoint = _snapshot.ContactPosition;
            }

            DropUnreachableSight(deltaTime);

            _sight.Tick(deltaTime, _snapshot.HasSight, _snapshot.SightPosition);

            _motion.Tick(deltaTime);
            if (_snapshot.HasSight)
            {
                _motion.Observe(_snapshot.SightPosition);
            }
        }

        /// <summary>
        /// 이미 지켜보다 포기한, 닿을 수 없는 대상의 시야를 없는 것으로 다룬다. 접촉은 거르지 않는다.
        /// 대상이 닿을 수 있는 곳으로 나오면 바로 다시 반응한다.
        /// </summary>
        private void DropUnreachableSight(float deltaTime)
        {
            if (!_ignoreUnreachableSight || (_state != EnemyState.Patrol && _state != EnemyState.Investigate))
            {
                return;
            }

            if (!_snapshot.HasSight)
            {
                _unreachableForgetTimer += deltaTime;
                if (_unreachableForgetTimer >= UnreachableForgetSeconds)
                {
                    _ignoreUnreachableSight = false;
                }

                return;
            }

            if (IsReachable(_snapshot.SightPosition, deltaTime))
            {
                _ignoreUnreachableSight = false;
                return;
            }

            _unreachableForgetTimer = 0f;
            _snapshot.HasSight = false;
        }

        /// <summary>
        /// 대상에게 걸어서 닿을 수 있는가. 실제 판정은 간격을 두고 이동 담당에게 묻는다.
        /// 있음 → 없음은 연속 <see cref="UnreachableConfirmCount"/> 번 확인됐을 때만, 없음 → 있음은 바로 바뀐다.
        /// </summary>
        private bool IsReachable(Vector3 position, float deltaTime)
        {
            _reachTimer -= deltaTime;

            if (_reachTimer <= 0f)
            {
                _reachTimer = ReachCheckIntervalSeconds;
                bool reached = _motor.CanReach(position, out _nearestReachable);
                _unreachableStreak = reached ? 0 : _unreachableStreak + 1;

                if (reached)
                {
                    _reachable = true;
                }
                else if (_reachUnknown || _unreachableStreak >= UnreachableConfirmCount)
                {
                    _reachable = false;
                }

                _reachUnknown = false;
            }

            return _reachable;
        }

        /// <summary>따라갈 흔적이 있는가. 무시 중이거나 갈 수 없어 포기한 흔적은 없는 것으로 본다.</summary>
        private bool HasUsableTrace()
        {
            if (!_snapshot.HasTrace || _ignoreTraces)
            {
                return false;
            }

            return _abandonedTraceTimer <= 0f || !IsSamePoint(_snapshot.TracePosition, _abandonedTrace);
        }

        private static bool IsSamePoint(Vector3 a, Vector3 b)
        {
            return HorizontalSqrDistance(a, b) <= SamePointDistance * SamePointDistance;
        }

        private static float HorizontalSqrDistance(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return dx * dx + dz * dz;
        }

        // 이동 공통 --------------------------------------------------------

        /// <summary>새 지점으로 떠난다. 막힘 판정과 두리번거림을 처음부터 다시 센다.</summary>
        private void DepartTo(Vector3 destination, float speed)
        {
            _stall.Restart(_motor.Position);
            _look.Reset();
            _searchHolding = false;
            SetTarget(destination);
            _motor.MoveTo(destination, speed);
        }

        private bool IsStalled(float deltaTime)
        {
            return _stall.Advance(
                deltaTime, _motor.Position, _settings.Movement.StuckSeconds, _settings.Movement.StuckDistance);
        }

        /// <summary>멈춰 선 자리에서 좌우를 살핀다. 몸이 돌므로 시야도 함께 돈다.</summary>
        private void LookAround(float deltaTime, float glanceScale)
        {
            EnemyLookAroundSettings look = _settings.LookAround;
            if (look.Angle <= 0f)
            {
                return;
            }

            Vector3 point = _look.Advance(
                deltaTime, _motor.Position, _motor.Forward, look.Angle, look.GlanceSeconds * glanceScale, _random);

            _motor.Face(point, look.TurnSpeedDegrees, deltaTime);
        }

        // 순찰 -----------------------------------------------------------
        private bool TickPatrol(float deltaTime)
        {
            // 전환 3: 접촉·초근접 감지 → 정책이 고른 상태.
            // K-9 은 Alert, 곧바로 달려드는 유닛은 Chase 다.
            if (_snapshot.HasContact)
            {
                return EnterEngagement(
                    _engagement.OnContact(_state), _snapshot.ContactPosition);
            }

            // 전환 3b: 시야 포착 → 정책이 고른 상태.
            // K-9 기본 정책은 순찰 중에는 하울링 이력을 보지 않고 언제나 Alert 을 거친다
            // (TASK-005 2.3 답변 2). 접촉이 시야보다 우선한다.
            if (_snapshot.HasSight)
            {
                return EnterEngagement(
                    _engagement.OnSighted(_state, HowledRecently()), _snapshot.SightPosition);
            }

            // 전환 1: 간접 단서 → Investigate
            if (HasUsableTrace())
            {
                NoteTraceNoticed();
                return EnterInvestigate(_snapshot.TracePosition);
            }

            // 전환 2: 하울링 소집 수신 → Investigate.
            // 순찰에서는 확인 순서를 바꾸지 않는다 — 감지 단서가 먼저 걸리면 소집은 읽지 않는다.
            Vector3 summon;
            if (TryConsumeSummon(out summon))
            {
                return EnterInvestigate(SpreadSummon(summon));
            }

            AdvancePatrol(deltaTime);
            return false;
        }

        /// <summary>
        /// 순찰 커서가 고른 행동을 실행한다. 순회 규칙 자체는 <see cref="EnemyPatrolCursor"/> 가 안다.
        /// <para>
        /// 정지에는 목표 해제가 따라붙는다. <c>_hasTarget</c> 은 커서가 모르는 두뇌 고유 필드라
        /// 커서가 대신 지워 줄 수 없다(TASK-009 5.3-8).
        /// </para>
        /// </summary>
        private void AdvancePatrol(float deltaTime)
        {
            bool arrived = _motor.HasArrived;
            float wait = Mathf.Max(0f, _settings.Patrol.WaitSeconds + _patrolWaitOffset);

            Vector3 destination;
            EnemyPatrolAction action = _patrol.Advance(deltaTime, arrived, wait, out destination);

            // 가는 중인데 나아가지 못하면 그 지점을 포기하고 다음 지점으로 간다.
            if (action == EnemyPatrolAction.None && !arrived && !_patrol.IsIdle && IsStalled(deltaTime))
            {
                action = _patrol.SkipWaypoint(out destination);
            }

            if (action == EnemyPatrolAction.MoveTo)
            {
                // 편차는 지점마다 한 번만 뽑는다. 매 틱 뽑으면 대기 시간이 흔들린다.
                _patrolWaitOffset = (_random.Next01() * 2f - 1f) * _settings.Patrol.WaitJitterSeconds;
                DepartTo(destination, _settings.Movement.PatrolSpeed);
                return;
            }

            if (action == EnemyPatrolAction.Stop)
            {
                _motor.SlowToStop();
                _hasTarget = false;
                _look.Reset();
                return;
            }

            if (_patrol.IsWaiting)
            {
                LookAround(deltaTime, 1f);
            }
            else if (_patrol.IsIdle)
            {
                // 계속 서 있는 개가 짧은 간격으로 고개를 돌리면 불안해 보인다. 한쪽을 더 오래 본다.
                LookAround(deltaTime, IdleGlanceScale);
            }
        }

        private const float IdleGlanceScale = 4f;

        // 조사 -----------------------------------------------------------
        private bool TickInvestigate(float deltaTime)
        {
            // 감지 여부와 무관하게 매 틱 소집을 확인한다.
            // 읽지 않고 두면 채널에 남아 있다가 한참 뒤에 뒤늦게 발동한다.
            Vector3 summon;
            bool hasSummon = TryConsumeSummon(out summon);

            // 전환 5: 접촉·초근접 감지 → 정책이 고른 상태.
            // K-9 기본 정책에서 접촉은 하울링 쿨다운과 무관하게 언제나 Alert 다 —
            // "Chase 의 유일한 근거는 시야"라는 기획 규칙(GAME_DESIGN.md 3.3)을 깨지 않기 위해서다.
            // 그래서 이 분기가 시야 분기보다 앞에 있어야 한다.
            if (_snapshot.HasContact)
            {
                return EnterEngagement(
                    _engagement.OnContact(_state), _snapshot.ContactPosition);
            }

            // 전환 5b: 시야 포착 → 정책이 고른 상태.
            // K-9 기본 정책은 조사 중에 다시 눈으로 확인하면 하울링부터 다시 낸다(TASK-005 2.3 답변 2).
            // 다만 방금 하울링했다면 동료는 이미 불렀으므로 다시 짖지 않고 바로 달려든다
            // (TASK-007 2.3 원인 E). 이 우회가 없으면 콘 경계의 대상 앞에서
            // Alert → Investigate → Alert 이 무한히 반복된다.
            if (_snapshot.HasSight)
            {
                return EnterEngagement(
                    _engagement.OnSighted(_state, HowledRecently()), _snapshot.SightPosition);
            }

            // 신규 흔적을 받으면 목표를 갱신하고 무감지 타이머를 되돌린다.
            // 같은 틱에 소집이 겹쳐도 감지가 이긴다 — 직접 본 것이 전해 들은 것보다 신뢰도가 높다.
            // 이때도 소집은 위에서 이미 소비했으므로 채널에 남지 않는다.
            bool stalled = false;
            if (HasUsableTrace())
            {
                Vector3 next = _snapshot.TracePosition;
                stalled = _hasTarget && IsSamePoint(next, _target) && IsStalled(deltaTime);

                if (!stalled)
                {
                    NoteTraceNoticed();
                    _noDetectionTimer = 0f;
                    SetInvestigateTarget(next);
                    return false;
                }

                // 흔적이 벽 너머처럼 갈 수 없는 곳에 있다. 포기하지 않으면 매 틱 같은 흔적이
                // 무감지 타이머를 되돌려 영원히 그 앞에 서 있게 된다.
                _abandonedTrace = next;
                _abandonedTraceTimer = AbandonedTraceIgnoreSeconds;
            }

            // 소집 수신 — 목표를 새 좌표로 교체하고 무감지 타이머를 되돌린다. 상태는 유지된다.
            if (hasSummon)
            {
                _noDetectionTimer = 0f;
                SetInvestigateTarget(SpreadSummon(summon));
                return false;
            }

            // 목표에 도달했더라도 타이머는 계속 흐른다.
            _noDetectionTimer += deltaTime;

            // 전환 4: 20초간 신규 감지 없음 → Patrol
            if (_noDetectionTimer >= _settings.Investigate.GiveUpSeconds)
            {
                return EnterPatrol();
            }

            // 단서가 없는 동안에는 마지막 위치 → 도망간 방향 → 주변 지점 순서로 확인한다.
            AdvanceSearch(deltaTime, stalled);
            return false;
        }

        /// <summary>
        /// 조사 목표를 새 좌표로 옮긴다. 배회 기준점도 함께 따라간다.
        /// </summary>
        private void SetInvestigateTarget(Vector3 destination)
        {
            _wanderCursor.SetAnchor(destination);

            // 같은 흔적이 매 틱 다시 들어온다. 그때마다 막힘 시간을 되돌리면 막힌 것을 영영 알아채지 못한다.
            if (_hasTarget && !_searchHolding && IsSamePoint(destination, _target))
            {
                SetTarget(destination);
                _motor.MoveTo(destination, InvestigateSpeedNow());
                return;
            }

            DepartTo(destination, InvestigateSpeedNow());
        }

        /// <summary>
        /// 소집 좌표를 그대로 쓰지 않고 주변으로 흩어 준다.
        /// <para>
        /// 같은 좌표를 받은 동료들이 한 점에 몰려 서로 막는 것을 피한다.
        /// 반경이 0 이하거나 지점 제공자가 없거나 지점을 못 고르면 받은 좌표를 그대로 돌려준다.
        /// </para>
        /// <para>
        /// <b>소집 좌표에만 쓴다.</b> 흔적·시야·마지막 접촉 좌표는 이미 개별 좌표라 흩을 이유가 없다.
        /// </para>
        /// </summary>
        private Vector3 SpreadSummon(Vector3 summon)
        {
            float spread = _hasInvestigateOverride ? _overrideSpreadRadius : _settings.Alert.SummonSpreadRadius;
            return _wanderCursor.Spread(summon, spread);
        }

        /// <summary>
        /// 조사 지점을 차례로 확인한다. 다음에 어디로 갈지는 <see cref="EnemyWanderCursor"/> 가 안다.
        /// 도착한 지점에서는 다음 지점으로 떠날 때까지 좌우를 살핀다.
        /// <para>
        /// <b>무감지 타이머(<c>_noDetectionTimer</c>)를 절대 건드리지 않는다.</b>
        /// 건드리면 개가 조사 상태를 영원히 떠나지 못한다.
        /// </para>
        /// </summary>
        /// <param name="stalled">이번 틱에 이미 막힌 것으로 판정됐는가(흔적을 따라가던 중).</param>
        private void AdvanceSearch(float deltaTime, bool stalled)
        {
            bool arrived = _searchHolding || _motor.HasArrived;

            if (!stalled && !arrived)
            {
                stalled = IsStalled(deltaTime);
            }

            Vector3 point;
            bool picked;

            if (stalled)
            {
                // 연출이 조사 범위를 지정했으면 그 기준점을 지킨다 — 막힌 자리로 옮기면 지정한 곳을 벗어난다.
                if (!_hasInvestigateOverride)
                {
                    _wanderCursor.ReanchorIfUnreached(_motor.Position);
                }

                picked = _wanderCursor.TrySkip(InvestigateWanderRadiusNow(), out point);
            }
            else
            {
                picked = _wanderCursor.TryAdvance(
                    deltaTime,
                    arrived,
                    _settings.Investigate.WanderIntervalSeconds,
                    InvestigateWanderRadiusNow(),
                    out point);
            }

            if (picked)
            {
                DepartTo(point, InvestigateSpeedNow());
                return;
            }

            if (stalled)
            {
                // 갈 곳을 못 골랐다. 벽에 대고 계속 밀지 않고 서서 살피다가 다음 주기에 다시 고른다.
                _searchHolding = true;
                _look.Reset();
                _motor.SlowToStop();
                return;
            }

            if (arrived)
            {
                LookAround(deltaTime, 1f);
            }
        }

        // 경계 -----------------------------------------------------------
        private bool TickAlert(float deltaTime)
        {
            // 감지 여부와 무관하게 매 틱 소집을 확인한다.
            // 소비만 하고 상태는 바꾸지 않는다 — 자기 하울링이 남의 하울링보다 우선이다.
            Vector3 summon;
            if (TryConsumeSummon(out summon))
            {
                _pendingSummon = summon;
                _hasPendingSummon = true;
            }

            _alertTimer += deltaTime;

            // 경계 내내 경보 지점 쪽으로 몸만 돌린다(TASK-006 요구 A). 위치는 그대로다.
            _motor.Face(SelectAlertAim(), _settings.Alert.TurnSpeedDegrees, deltaTime);

            // 경계 유지 시간 안에는 어디로도 가지 않는다. 0 이면 이 구속이 사실상 없다.
            // 조준은 위에서 이미 했다 — 여기서 막는 것은 이동 명령뿐이다(조준은 이동이 아니다).
            if (_alertTimer < _settings.Alert.HoldSeconds)
            {
                return false;
            }

            // 전환 6: 유지 시간이 지났고 시야가 있으면 하울링이 남아 있어도 즉시 추격한다(TASK-008 2.4).
            // 시야가 없으면 절대 Chase 로 가지 않는다(GAME_DESIGN.md 3.3 원문).
            if (_snapshot.HasSight)
            {
                return EnterChase(_snapshot.SightPosition);
            }

            // 이번 틱에 안 보여도 최근에 봤으면 추격한다(TASK-007 2.3 원인 B·D).
            // 판정이 단 한 틱만 열려 있으면 차폐 레이 한 번, 각도 흔들림 한 번에
            // 기다린 하울링이 통째로 무효가 된다. 기억이 그 창을 넓힌다.
            // 마지막으로 본 좌표를 향해 달린다 — Chase 의 시야 소실 타이머가 여기서부터 돈다.
            if (_sight.IsWarm(_settings.Perception.SightMemorySeconds))
            {
                return EnterChase(_sight.LastSeenPosition);
            }

            // 전환 7: 시야도 기억도 없다 — 하울링 시간을 다 채운 뒤에 조사로 넘어간다.
            // 이 게이트만 Alert.HowlDurationSeconds 를 쓴다.
            // 두 게이트가 순차 평가되므로 실제 조사 전환 시점은 max(Alert.HoldSeconds, Alert.HowlDurationSeconds) 다.
            // 유지 시간을 하울링 시간보다 크게 주면 조사 전환도 그만큼 늦어진다 — 갇히지는 않는다.
            if (_alertTimer < _settings.Alert.HowlDurationSeconds)
            {
                return false;
            }

            // 전환 7 본문.
            // 기획서에 없는 보완이다(TASK-002 5.2). 없으면 Alert 에서 영구 정지한다.
            // Alert 중에 소집을 받아 두었으면 그 좌표를 조사한다 — 이때만 분산이 붙는다.
            // 소집이 없을 때의 마지막 접촉 좌표에는 분산을 붙이지 않는다.
            Vector3 destination = _hasPendingSummon ? SpreadSummon(_pendingSummon) : _lastContactPoint;
            _hasPendingSummon = false;
            return EnterInvestigate(destination);
        }

        // 추격 -----------------------------------------------------------
        private bool TickChase(float deltaTime)
        {
            // 추격 중에는 소집을 무시한다. 다만 읽지 않고 두면 채널에 남아 있다가
            // 한참 뒤 순찰로 돌아간 순간 발동하므로, 소비해서 버린다(TASK-003 A-3).
            Vector3 discarded;
            TryConsumeSummon(out discarded);

            if (_snapshot.HasSight)
            {
                // 시야가 유지되는 동안 매 틱 목표 좌표를 갱신한다.
                _lostSightTimer = 0f;
                return Pursue(_snapshot.SightPosition, deltaTime);
            }

            // 문을 부수느라 서 있는 동안에는 보이지 않는 것이 당연하다. 놓친 시간을 세지 않고,
            // 다 부순 뒤에는 방금 놓친 것처럼 다시 쫓는다(유예가 처음부터 다시 돈다).
            if (_motor.IsBusyAtDoor)
            {
                _lostSightTimer = 0f;
                _predicting = false;
                return false;
            }

            _lostSightTimer += deltaTime;

            // 전환 8: 5초 이상 시야 소실 → Investigate.
            // 이 검사는 반드시 이동보다 먼저다 — 상태를 떠나는 틱에 쓸모없는 이동 명령이 나가지 않게 한다.
            if (_lostSightTimer >= _settings.Chase.LoseSightSeconds)
            {
                return EnterSearch();
            }

            // 보지 못해도 몸이 닿았으면 어디 있는지 안다. 추격의 근거는 여전히 시야뿐이므로 소실 타이머는 되돌리지 않는다.
            if (_snapshot.HasContact)
            {
                return Pursue(_snapshot.ContactPosition, deltaTime);
            }

            // 시야를 놓친 직후의 유예: 모퉁이를 돈 순간 바로 놓치지 않도록 실제 좌표를 조금 더 따라간다.
            // 유예가 지나면 좌표 통로를 더 읽지 않는다 — 보지 못한 플레이어가 숨은 곳을 알아서는 안 된다.
            // _lostSightTimer 는 되돌리지 않는다 — 되돌리면 5초가 영원히 오지 않는다.
            bool inGrace = _lostSightTimer < _settings.Chase.TrackGraceSeconds;
            Vector3 tracked;
            if (inGrace && _tracker != null && _tracker.TryTrack(_lastKnown, out tracked) && !IsInSafeZone(tracked))
            {
                _motion.Observe(tracked);
                return Pursue(tracked, deltaTime);
            }

            if (_blocked)
            {
                return TickBlocked(deltaTime);
            }

            if (inGrace)
            {
                return false;
            }

            if (!_predicting)
            {
                BeginPrediction();
                return false;
            }

            // 추정 지점까지 왔는데 없다. 남은 시간 동안 그 자리에서 살핀다.
            if (_motor.HasArrived)
            {
                LookAround(deltaTime, 1f);
            }

            return false;
        }

        /// <summary>위치를 아는 대상을 쫓는다. 닿을 수 없는 곳이면 가장 가까운 지점에서 지켜본다.</summary>
        private bool Pursue(Vector3 position, float deltaTime)
        {
            _lastKnown = position;
            _predicting = false;

            if (!IsReachable(position, deltaTime))
            {
                return TickBlocked(deltaTime);
            }

            _blocked = false;
            SetChaseBraking(false);
            SetTarget(position);
            _motor.MoveTo(position, _settings.Movement.ChaseSpeed);
            return false;
        }

        /// <summary>
        /// 닿을 수 없는 대상 앞에서의 행동: 갈 수 있는 가장 가까운 지점까지 가서 대상 쪽을 보다가, 시간이 지나면 수색으로 넘어간다.
        /// 이동 명령은 처음 한 번과, 대상이 움직여 그 지점이 크게 바뀌었을 때만 낸다.
        /// </summary>
        private bool TickBlocked(float deltaTime)
        {
            if (!_blocked)
            {
                _blocked = true;
                _blockedTimer = 0f;
                _watchTimer = 0f;
                SetChaseBraking(true);
                MoveToBlockedPoint();
            }
            else if (HorizontalSqrDistance(_nearestReachable, _blockedPoint) >
                     BlockedRepositionDistance * BlockedRepositionDistance)
            {
                MoveToBlockedPoint();
            }

            _blockedTimer += deltaTime;

            if (_motor.HasArrived)
            {
                _watchTimer += deltaTime;
                _motor.Face(_lastKnown, _settings.Alert.TurnSpeedDegrees, deltaTime);
            }

            // 대상이 덕트 안을 계속 기어 다니면 그 아래를 따라다니느라 도착하지 못한다. 전체 시간에도 상한을 둔다.
            float watch = _settings.Chase.UnreachableWatchSeconds;
            if (_watchTimer >= watch || _blockedTimer >= watch + _settings.Chase.LoseSightSeconds)
            {
                return EnterSearch();
            }

            return false;
        }

        private void MoveToBlockedPoint()
        {
            _blockedPoint = _nearestReachable;
            Vector3 destination = IsInSafeZone(_blockedPoint) ? _motor.Position : _blockedPoint;
            SetTarget(destination);
            _motor.MoveTo(destination, _settings.Movement.ChaseSpeed);
        }

        /// <summary>
        /// 유예가 끝났다. 마지막으로 안 위치에서 그때의 방향으로 추정한 지점까지 달린다. 명령은 여기서 한 번만 낸다.
        /// 방향을 모르면 이미 마지막 위치로 가고 있으므로 새 명령이 없다.
        /// </summary>
        private void BeginPrediction()
        {
            _predicting = true;
            _look.Reset();
            SetChaseBraking(true);

            Vector3 direction;
            float speed;
            if (!_motion.TryGetHeading(out direction, out speed))
            {
                return;
            }

            float distance = Mathf.Min(
                speed * _settings.Chase.PredictSeconds, _settings.Chase.PredictMaxDistance);

            Vector3 predicted;
            if (!TryProject(_lastKnown, direction, distance, out predicted))
            {
                return;
            }

            SetTarget(predicted);
            _motor.MoveTo(predicted, _settings.Movement.ChaseSpeed);
        }

        /// <summary>한 방향으로 걸어갈 수 있는 지점. 벽에 바로 막히거나 출입 금지 구역이면 false.</summary>
        private bool TryProject(Vector3 from, Vector3 direction, float distance, out Vector3 point)
        {
            point = from;

            if (distance <= 0f)
            {
                return false;
            }

            Vector3 limited = _motor.LimitToWalkable(from, from + direction * distance);
            if (HorizontalSqrDistance(from, limited) < MinProjectDistance * MinProjectDistance || IsInSafeZone(limited))
            {
                return false;
            }

            point = limited;
            return true;
        }

        private const float MinProjectDistance = 0.5f;

        private void SetChaseBraking(bool braking)
        {
            if (_chaseBraking == braking)
            {
                return;
            }

            _chaseBraking = braking;
            ApplyMotionProfile(braking);
        }

        /// <summary>
        /// 추격을 끝내고 수색으로 들어간다: 마지막 위치 → 도망간 방향 → 주변.
        /// </summary>
        private bool EnterSearch()
        {
            if (_blocked)
            {
                _ignoreUnreachableSight = true;
                _unreachableForgetTimer = 0f;
            }

            // 대상이 천장처럼 갈 수 없는 곳에 있었으면 그 아래부터 확인한다.
            Vector3 start;
            _motor.CanReach(_lastKnown, out start);

            Vector3 direction;
            float speed;
            Vector3 flee = start;

            // 연출이 조사 범위를 지정했으면 그 범위를 벗어나는 확인은 하지 않는다.
            bool hasFlee = !_hasInvestigateOverride
                && _motion.TryGetHeading(out direction, out speed)
                && TryProject(start, direction, _settings.Investigate.FleeSearchDistance, out flee);

            EnterInvestigate(start);

            if (hasFlee)
            {
                _wanderCursor.QueueNext(flee);
            }

            return true;
        }

        // 상태 진입 시 행동 ------------------------------------------------

        /// <summary>
        /// 이동의 성격을 상태에 맞게 한 번 지정한다.
        /// <para>
        /// <b>상태 진입과, 추격 안에서 쫓는 방식이 바뀔 때(<see cref="SetChaseBraking"/>)만 부른다.</b> 매 틱 부르면 같은 값을 반복해서 쓰게 되고,
        /// 이동 구현이 그때마다 내부 상태를 되돌릴 여지가 생긴다.
        /// 경계는 이동하지 않으므로 <see cref="EnterAlert"/> 에서는 부르지 않는다.
        /// </para>
        /// </summary>
        private void ApplyMotionProfile(bool brakeNearDestination)
        {
            _motor.SetMotionProfile(
                _settings.Movement.Acceleration, _settings.Movement.TurnSpeedDegrees, brakeNearDestination);
        }

        private bool EnterPatrol()
        {
            _state = EnemyState.Patrol;

            // 웨이포인트에는 곱게 서야 하므로 목적지 제동을 켠다.
            ApplyMotionProfile(true);

            // 진행 플래그만 되돌린다. 웨이포인트 번호는 유지된다 — 가던 지점부터 이어 간다.
            _patrol.Reset();
            _hasTarget = false;
            _stall.Restart(_motor.Position);
            _look.Reset();

            // 순찰 복귀는 완전한 포기다. 잔상까지 지운다.
            _sight.Forget();
            _motion.Reset();
            return true;
        }

        /// <summary>
        /// 하울링 쿨다운 안에 있는가. 정책이 판단 재료로 쓴다.
        /// <para>읽기만 하므로 어느 상태에서 불러도 부작용이 없다.</para>
        /// </summary>
        private bool HowledRecently()
        {
            return _howl.HowledWithin(_settings.Alert.HowlCooldownSeconds);
        }

        /// <summary>정책이 고른 상태로 진입한다. 교전 대상 좌표를 함께 넘긴다.</summary>
        /// <remarks>
        /// <c>Alert</c>·<c>Chase</c> 외의 값이 오면 <c>Alert</c> 로 떨어뜨린다.
        /// 예외를 던지지 않는다 — 두뇌가 틱 중에 죽으면 개가 그 자리에서 얼어붙는다.
        /// </remarks>
        private bool EnterEngagement(EnemyState next, Vector3 position)
        {
            if (next == EnemyState.Chase)
            {
                return EnterChase(position);
            }

            return EnterAlert(position);
        }

        private bool EnterInvestigate(Vector3 target)
        {
            _state = EnemyState.Investigate;

            // 조사 지점에도 곱게 선다.
            ApplyMotionProfile(true);

            _noDetectionTimer = 0f;
            _wanderCursor.SetAnchor(target);
            DepartTo(target, InvestigateSpeedNow());
            return true;
        }

        private bool EnterAlert(Vector3 contactPoint)
        {
            NoteSpottedFrom(_state);
            _state = EnemyState.Alert;
            _lastContactPoint = contactPoint;
            _alertTimer = 0f;
            _hasPendingSummon = false;

            // 진입 시 행동 — 즉시 정지 후 하울링 1회.
            _motor.Stop();
            _patrol.NotifyStopped();
            SetTarget(contactPoint);

            if (_alert != null)
            {
                _alert.Broadcast(_motor.Position, _settings.Alert.HowlRadius);
            }

            // 짖은 시각을 되돌린다. 채널이 없어도(소집을 못 보내도) 하울링 자체는 일어난 것으로 본다 —
            // 쿨다운이 재는 것은 "동료를 불렀는가"가 아니라 "방금 짖어서 대상을 놓쳤는가"다.
            _howl.MarkHowled();

            return true;
        }

        private bool EnterChase(Vector3 target)
        {
            NoteSpottedFrom(_state);
            _state = EnemyState.Chase;

            // 추격의 목적지는 대상 본인이라 늘 목적지 근처다. 제동을 켜면 내내 브레이크가 걸린다(TASK-008 2.3).
            // 이동 명령보다 먼저 걸어야 이번 이동부터 새 성격이 적용된다.
            ApplyMotionProfile(false);
            _chaseBraking = false;

            _lostSightTimer = 0f;
            _lastKnown = target;
            _predicting = false;
            _blocked = false;
            _reachTimer = 0f;
            _reachUnknown = true;
            _unreachableStreak = 0;
            _ignoreUnreachableSight = false;
            SetTarget(target);
            _motor.MoveTo(target, _settings.Movement.ChaseSpeed);
            return true;
        }

        /// <summary>
        /// 소집 채널을 한 번 읽는다. 채널이 없으면 소집이 없는 것으로 다룬다.
        /// <para>호출한 상태는 결과를 쓰든 버리든 <b>읽은 것 자체로 채널을 비운다</b>.</para>
        /// </summary>
        private bool TryConsumeSummon(out Vector3 target)
        {
            if (_alert == null)
            {
                target = default(Vector3);
                return false;
            }

            return _alert.TryConsumeSummon(out target);
        }

        /// <summary>
        /// 경계 중 몸을 돌릴 좌표를 고른다.
        /// <para>
        /// 3단이다 — 이번 틱 시야 &gt; 아직 따뜻한 마지막 목격 좌표 &gt; 마지막 경보 지점.
        /// 시야가 살아 있으면 그쪽이 가장 정확하고, 한 프레임 깜빡였을 뿐이라면
        /// 경보 지점으로 홱 돌아가는 대신 방금 본 쪽을 계속 본다(TASK-007 2.3 원인 D).
        /// </para>
        /// </summary>
        private Vector3 SelectAlertAim()
        {
            if (_snapshot.HasSight)
            {
                return _snapshot.SightPosition;
            }

            if (_sight.IsWarm(_settings.Perception.SightMemorySeconds))
            {
                return _sight.LastSeenPosition;
            }

            return _lastContactPoint;
        }

        private void SetTarget(Vector3 target)
        {
            _target = target;
            _hasTarget = true;
        }
    }
}
