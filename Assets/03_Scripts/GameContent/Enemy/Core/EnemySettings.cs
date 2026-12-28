using System;
using UnityEngine;

namespace Pawntom.Enemy.Core
{
    /// <summary>
    /// 이동 관련 수치. 상태와 무관하게 "몸이 어떻게 움직이는가" 를 정한다.
    /// </summary>
    [Serializable]
    public class EnemyMovementSettings
    {
        // 속도의 정본은 아래 세 필드다. 씬의 Nav Mesh Agent 에 보이는 Speed 는 파생값이라,
        // 이동 명령이 나갈 때마다 아래 값으로 덮어써진다. 툴팁에 같은 내용을 적어 둔다.
        [Tooltip("순찰 중 이동 속도. 속도의 정본은 여기다 — 이 값이 Nav Mesh Agent 의 Speed 를 덮어쓴다. 속도는 여기서 조정한다")]
        [SerializeField] private float _patrolSpeed = 2.0f;

        [Tooltip("추격 중 이동 속도. 순찰보다 빨라야 한다. 속도의 정본은 여기다 — 이 값이 Nav Mesh Agent 의 Speed 를 덮어쓴다. 속도는 여기서 조정한다")]
        [SerializeField] private float _chaseSpeed = 4.5f;

        [Tooltip("조사 중 이동 속도. 순찰·추격과 따로 조절한다")]
        [SerializeField] private float _investigateSpeed = 1.5f;

        [Tooltip("이동 가속도(m/s²). 낮으면 방향을 튼 뒤 다시 속도를 내는 데 오래 걸린다. 추격 속도 ÷ 이 값 = 최고 속도까지 걸리는 초")]
        [SerializeField] private float _acceleration = 30f;

        [Tooltip("이동 중 몸이 도는 속도(도/초). 이동 명령과 함께 나간다. 경계(Alert) 그룹의 Turn Speed Degrees — 제자리 조준 회전 — 와는 다른 값이다")]
        [SerializeField] private float _turnSpeedDegrees = 540f;

        [Tooltip("플레이어를 쫓을 때 그 앞에서 멈추는 거리(m). 0 이면 대상 몸 안까지 파고들어 플레이어를 계속 밀어낸다. " +
                 "에이전트 반지름 + 플레이어 반지름보다 조금 크게 둔다. 흔적·웨이포인트에는 쓰지 않는다(흔적은 도달 거리 안에 들어가야 지워진다)")]
        [SerializeField] private float _stopDistance = 1.1f;

        [Tooltip("다른 적과 목적지가 겹칠 때 둘 최소 간격(m). 0 이면 비키지 않는다(같은 웨이포인트·소집 좌표에서 겹침)")]
        [SerializeField] private float _separationDistance = 1.3f;

        [Tooltip("순찰·조사 중 멈출 때 감속에 걸리는 시간(초). 0 이면 즉시 멈춘다. 경계(하울링)와 스턴은 이 값과 무관하게 즉시 멈춘다")]
        [SerializeField, Min(0f)] private float _slowDownSeconds = 0.35f;

        [Tooltip("순찰·조사 이동 중 이 시간(초) 동안 나아가지 못하면 그 지점을 포기하고 다음 지점으로 간다. 0 이면 포기하지 않는다")]
        [SerializeField, Min(0f)] private float _stuckSeconds = 4f;

        [Tooltip("이 거리(m)보다 적게 움직였으면 나아가지 못한 것으로 본다")]
        [SerializeField, Min(0.01f)] private float _stuckDistance = 0.5f;

        [Tooltip("바닥에서 이 높이(m)를 넘는 곳에 있는 대상은 닿을 수 없는 것으로 본다(천장 환풍구는 약 3m). 플레이어 점프 높이보다 커야 한다")]
        [SerializeField, Min(0f)] private float _reachHeight = 1.8f;

        public float SlowDownSeconds { get { return _slowDownSeconds; } }

        public float StuckSeconds { get { return _stuckSeconds; } }

        public float StuckDistance { get { return _stuckDistance; } }

        public float ReachHeight { get { return _reachHeight; } }

        public float PatrolSpeed { get { return _patrolSpeed; } }

        public float StopDistance { get { return _stopDistance; } }

        public float SeparationDistance { get { return _separationDistance; } }

        public float ChaseSpeed { get { return _chaseSpeed; } }

        public float InvestigateSpeed { get { return _investigateSpeed; } }

        public float Acceleration { get { return _acceleration; } }

        public float TurnSpeedDegrees { get { return _turnSpeedDegrees; } }
    }

    /// <summary>
    /// 감지 수치. 시야·접촉 판정과 시야 기억을 함께 둔다.
    /// </summary>
    [Serializable]
    public class EnemyPerceptionSettings
    {
        [Tooltip("시야 거리(m)")]
        [SerializeField] private float _sightRange = 12f;

        [Tooltip("시야각 전체 폭(도). 정면 기준 좌우 절반씩 나뉜다")]
        [SerializeField] private float _sightAngle = 110f;

        [Tooltip("접촉·초근접으로 판정하는 거리(m)")]
        [SerializeField] private float _contactDistance = 1.5f;

        [Tooltip("시야에서 사라진 뒤에도 '본 것'으로 취급하는 시간(초). 0이면 기억하지 않고 이번 틱의 시야만 본다")]
        [SerializeField] private float _sightMemorySeconds = 1.0f;

        public float SightRange { get { return _sightRange; } }

        public float SightAngle { get { return _sightAngle; } }

        public float ContactDistance { get { return _contactDistance; } }

        public float SightMemorySeconds { get { return _sightMemorySeconds; } }
    }

    /// <summary>
    /// Patrol 상태 수치.
    /// </summary>
    [Serializable]
    public class EnemyPatrolSettings
    {
        [Tooltip("웨이포인트 도달로 인정하는 거리(m)")]
        [SerializeField] private float _arriveDistance = 0.5f;

        [Tooltip("웨이포인트 도달 후 다음으로 넘어가기까지의 대기 시간(초)")]
        [SerializeField] private float _waitSeconds = 1.0f;

        [Tooltip("대기 시간에 더하고 빼는 무작위 편차의 최대값(초). 지점마다 다시 뽑는다. 0 이면 늘 같은 시간을 기다린다")]
        [SerializeField, Min(0f)] private float _waitJitterSeconds = 0.4f;

        public float WaitJitterSeconds { get { return _waitJitterSeconds; } }

        public float ArriveDistance { get { return _arriveDistance; } }

        public float WaitSeconds { get { return _waitSeconds; } }
    }

    /// <summary>
    /// Alert 상태 수치. 하울링과 소집도 경계 중에 일어나므로 여기 둔다.
    /// </summary>
    [Serializable]
    public class EnemyAlertSettings
    {
        [Tooltip("하울링 지속 시간(초). 이 시간이 지나도 시야를 못 잡으면 조사로 전환한다")]
        [SerializeField] private float _howlDurationSeconds = 1.5f;

        [Tooltip("하울링 소집 반경(m). 기획서 명시값 30")]
        [SerializeField] private float _howlRadius = 30f;

        [Tooltip("하울링 후 이 시간 안에 시야를 다시 잡으면 하울링을 반복하지 않고 곧바로 추격한다(초)")]
        [SerializeField] private float _howlCooldownSeconds = 8f;

        [Tooltip("경계 중 목표 쪽으로 제자리에서 몸을 돌리는 속도(도/초). 0 이하면 돌지 않는다. 이동(Movement) 그룹의 Turn Speed Degrees — 이동 중 몸 회전 — 와는 다른 값이다")]
        [SerializeField] private float _turnSpeedDegrees = 360f;

        [Tooltip("경계 진입 후 제자리를 지키는 시간(초). 이 시간이 지나면 시야가 있는 즉시 추격한다. 0이면 하울링을 시작하자마자 달려든다")]
        [SerializeField] private float _holdSeconds = 0f;

        [Tooltip("소집 좌표 주변으로 흩어지는 반경(m). 0이면 분산하지 않고 소집 좌표로 그대로 간다")]
        [SerializeField] private float _summonSpreadRadius = 3f;

        public float HowlDurationSeconds { get { return _howlDurationSeconds; } }

        public float HowlRadius { get { return _howlRadius; } }

        public float HowlCooldownSeconds { get { return _howlCooldownSeconds; } }

        public float TurnSpeedDegrees { get { return _turnSpeedDegrees; } }

        public float HoldSeconds { get { return _holdSeconds; } }

        public float SummonSpreadRadius { get { return _summonSpreadRadius; } }
    }

    /// <summary>
    /// Investigate 상태 수치. 포기 시간과 배회 규칙.
    /// </summary>
    [Serializable]
    public class EnemyInvestigateSettings
    {
        [Tooltip("조사 중 신규 감지가 없을 때 순찰로 복귀하기까지의 시간(초). 기획서 명시값 20")]
        [SerializeField] private float _giveUpSeconds = 20f;

        [Tooltip("조사 기준점에서 배회할 수 있는 반경(m)")]
        [SerializeField] private float _wanderRadius = 3f;

        [Tooltip("배회 지점에 도달한 뒤 다음 지점을 고르기까지의 대기 시간(초)")]
        [SerializeField] private float _wanderIntervalSeconds = 2f;

        [Tooltip("고른 지점이 갈 수 없는 곳일 때 근처에서 갈 수 있는 곳을 찾는 허용 거리(m)")]
        [SerializeField] private float _wanderSampleDistance = 1.5f;

        [Tooltip("추격이 끊긴 뒤, 마지막 위치를 확인하고 나서 대상이 도망가던 방향으로 이만큼(m) 더 가서 확인한다. 0 이면 바로 주변을 배회한다")]
        [SerializeField, Min(0f)] private float _fleeSearchDistance = 8f;

        public float FleeSearchDistance { get { return _fleeSearchDistance; } }

        public float GiveUpSeconds { get { return _giveUpSeconds; } }

        public float WanderRadius { get { return _wanderRadius; } }

        public float WanderIntervalSeconds { get { return _wanderIntervalSeconds; } }

        public float WanderSampleDistance { get { return _wanderSampleDistance; } }
    }

    /// <summary>
    /// Chase 상태 수치. 시야를 놓친 뒤의 행동과 닿을 수 없는 대상 처리.
    /// </summary>
    [Serializable]
    public class EnemyChaseSettings
    {
        [Tooltip("추격 중 시야를 잃고 조사로 복귀하기까지의 시간(초). 기획서 명시값 5")]
        [SerializeField] private float _loseSightSeconds = 5f;

        [Tooltip("시야를 놓친 직후 대상의 실제 위치를 계속 따라가는 유예(초). 지나면 마지막으로 안 위치와 이동 방향으로 추정한 지점까지만 달린다")]
        [SerializeField, Min(0f)] private float _trackGraceSeconds = 1f;

        [Tooltip("추정 지점 = 마지막 위치 + 그때의 속도 x 이 시간(초). 0 이면 마지막 위치까지만 간다")]
        [SerializeField, Min(0f)] private float _predictSeconds = 1.5f;

        [Tooltip("추정 지점이 마지막 위치에서 떨어질 수 있는 최대 거리(m)")]
        [SerializeField, Min(0f)] private float _predictMaxDistance = 6f;

        [Tooltip("닿을 수 없는 대상을 가장 가까운 지점에서 바라보며 경계하는 시간(초). 지나면 수색으로 넘어간다")]
        [SerializeField, Min(0f)] private float _unreachableWatchSeconds = 3f;

        public float LoseSightSeconds { get { return _loseSightSeconds; } }

        public float TrackGraceSeconds { get { return _trackGraceSeconds; } }

        public float PredictSeconds { get { return _predictSeconds; } }

        public float PredictMaxDistance { get { return _predictMaxDistance; } }

        public float UnreachableWatchSeconds { get { return _unreachableWatchSeconds; } }
    }

    /// <summary>
    /// 멈춰 섰을 때 좌우를 살피는 동작의 수치. 순찰 대기와 수색 지점에서 함께 쓴다.
    /// </summary>
    [Serializable]
    public class EnemyLookAroundSettings
    {
        [Tooltip("정면에서 좌우로 트는 최대 각도(도). 0 이면 두리번거리지 않는다. 시야각과 합쳐져 볼 수 있는 범위가 넓어진다")]
        [SerializeField, Range(0f, 120f)] private float _angle = 55f;

        [Tooltip("한쪽을 바라보는 평균 시간(초)")]
        [SerializeField, Min(0.1f)] private float _glanceSeconds = 0.7f;

        [Tooltip("두리번거릴 때 몸이 도는 속도(도/초). 경계 조준보다 느려야 살피는 것처럼 보인다")]
        [SerializeField, Min(0f)] private float _turnSpeedDegrees = 180f;

        public float Angle { get { return _angle; } }

        public float GlanceSeconds { get { return _glanceSeconds; } }

        public float TurnSpeedDegrees { get { return _turnSpeedDegrees; } }
    }

    /// <summary>
    /// 흔적 추적 수치. 털공 같은 간접 단서를 언제 발견하고 언제 다 봤다고 할지 정한다.
    /// </summary>
    [Serializable]
    public class EnemyTraceSettings
    {
        [Tooltip("흔적을 발견하는 반경(m). 이 안에 들어온 흔적만 조사 목표가 된다")]
        [SerializeField] private float _detectionRadius = 8f;

        [Tooltip("흔적에 도달했다고 보고 없애는 거리(m). Investigate 그룹의 Wander Radius 보다 작아야 배회 중에 엉뚱한 흔적이 사라지지 않는다")]
        [SerializeField] private float _reachDistance = 1.0f;

        public float DetectionRadius { get { return _detectionRadius; } }

        public float ReachDistance { get { return _reachDistance; } }
    }

    /// <summary>
    /// 공격(접촉 피해) 수치. GAME_DESIGN.md 3.7 "적 AI 충돌로 HP 0 이하" — 피해량·간격은 기획서에 없어 시작값이며 L3 에서 조정한다.
    /// </summary>
    [Serializable]
    public class EnemyAttackSettings
    {
        [Tooltip("추격 중 플레이어에게 닿았을 때 한 번에 깎는 체력")]
        [SerializeField, Min(0f)] private float _damage = 20f;

        [Tooltip("공격이 닿는 수평 거리(m). 추격 멈춤 거리(Movement 그룹 Stop Distance)보다 커야 멈춘 자리에서 닿는다")]
        [SerializeField, Min(0f)] private float _range = 1.5f;

        [Tooltip("공격 뒤 같은 플레이어를 다시 물기까지의 시간(초)")]
        [SerializeField, Min(0.05f)] private float _cooldownSeconds = 1.0f;

        [Tooltip("플레이어를 한 번 문 뒤 이 시간(초) 동안 스턴 — 그 자리에 멈춰 서서 아무것도 하지 않는다. 0 이면 스턴 없음")]
        [SerializeField, Min(0f)] private float _stunSecondsAfterAttack = 2f;

        public float Damage { get { return _damage; } }

        public float StunSecondsAfterAttack { get { return _stunSecondsAfterAttack; } }

        public float Range { get { return _range; } }

        public float CooldownSeconds { get { return _cooldownSeconds; } }
    }

    /// <summary>
    /// 닫힌 문을 다루는 적(브루투스)의 수치. 문을 다루지 않는 K-9 은 쓰지 않는다.
    /// 몇 번을 버티는지는 문이 정한다.
    /// </summary>
    [Serializable]
    public class EnemyDoorSettings
    {
        [Tooltip("순찰 중 닫힌 문에 이만큼 다가오면 문을 연다(m). 걸어가는 동안 다 열려야 멈칫하지 않는다")]
        [SerializeField, Min(0.5f)] private float _openDistance = 3.2f;

        [Tooltip("문을 들이받을 때 서는 거리(m)")]
        [SerializeField, Min(0.5f)] private float _standDistance = 1.45f;

        [Tooltip("문 앞에 선 뒤 첫 충돌까지의 시간(초). 들이받는 동작에서 어깨가 닿는 순간과 같아야 한다")]
        [SerializeField, Min(0.05f)] private float _firstImpactSeconds = 0.55f;

        [Tooltip("충돌 간격(초). 기획 §3.3: 3초간 3회")]
        [SerializeField, Min(0.1f)] private float _impactIntervalSeconds = 1f;

        [Tooltip("문을 향해 몸을 돌리는 속도(도/초)")]
        [SerializeField, Min(30f)] private float _turnSpeedDegrees = 540f;

        public float OpenDistance { get { return _openDistance; } }

        public float StandDistance { get { return _standDistance; } }

        public float FirstImpactSeconds { get { return _firstImpactSeconds; } }

        public float ImpactIntervalSeconds { get { return _impactIntervalSeconds; } }

        public float TurnSpeedDegrees { get { return _turnSpeedDegrees; } }
    }

    /// <summary>
    /// K-9 한 마리의 수치 설정.
    /// <para>
    /// 별도 애셋 파일 없이 인스펙터에서 개체마다 다른 값을 줄 수 있도록
    /// <see cref="SerializableAttribute"/> 를 붙인 일반 클래스로 둔다.
    /// </para>
    /// <para>
    /// 수치는 상태 머신의 상태 이름과 같은 이름의 그룹으로 나눠 둔다 —
    /// "Chase 가 느리다" 면 <see cref="Chase"/> 를 연다.
    /// 상태와 무관한 공통 수치는 <see cref="Movement"/> 와 <see cref="Perception"/> 에 있다.
    /// </para>
    /// <para>
    /// 기본값 출처 — 20초 / 30m / 5초는 GAME_DESIGN.md 3.3 명시값,
    /// 나머지는 TASK-002 2.2 에서 정한 시작값이며 L3(감각) 에서 사용자가 조정한다.
    /// </para>
    /// </summary>
    [Serializable]
    public class EnemySettings
    {
        [SerializeField] private EnemyMovementSettings _movement = new EnemyMovementSettings();
        [SerializeField] private EnemyPerceptionSettings _perception = new EnemyPerceptionSettings();
        [SerializeField] private EnemyPatrolSettings _patrol = new EnemyPatrolSettings();
        [SerializeField] private EnemyAlertSettings _alert = new EnemyAlertSettings();
        [SerializeField] private EnemyInvestigateSettings _investigate = new EnemyInvestigateSettings();
        [SerializeField] private EnemyChaseSettings _chase = new EnemyChaseSettings();
        [SerializeField] private EnemyTraceSettings _trace = new EnemyTraceSettings();
        [SerializeField] private EnemyAttackSettings _attack = new EnemyAttackSettings();
        [SerializeField] private EnemyLookAroundSettings _lookAround = new EnemyLookAroundSettings();
        [SerializeField] private EnemyDoorSettings _doors = new EnemyDoorSettings();

        public EnemyLookAroundSettings LookAround { get { return _lookAround; } }

        /// <summary>문을 열고 부수는 적(브루투스)의 수치.</summary>
        public EnemyDoorSettings Doors { get { return _doors; } }

        public EnemyMovementSettings Movement { get { return _movement; } }

        public EnemyAttackSettings Attack { get { return _attack; } }

        public EnemyPerceptionSettings Perception { get { return _perception; } }

        public EnemyPatrolSettings Patrol { get { return _patrol; } }

        public EnemyAlertSettings Alert { get { return _alert; } }

        public EnemyInvestigateSettings Investigate { get { return _investigate; } }

        public EnemyChaseSettings Chase { get { return _chase; } }

        public EnemyTraceSettings Trace { get { return _trace; } }
    }
}
