using System.Collections.Generic;
using Pawntom.Enemy.Adapters;
using Pawntom.Enemy.Authoring;
using Pawntom.Enemy.Core;
using Pawntom.PlayerAnimation;
using UnityEngine;

namespace Pawntom.EnemyBridge
{
    /// <summary>
    /// 적 모델 연출: Idle / 이동(Walk↔Run) / 물기(Attack), 그리고 내비메시와 실제 바닥의 높이 차 보정.
    /// <para>
    /// 동기화 없이 모든 피어에서 같은 모습이 나오도록 피어마다 볼 수 있는 값만 쓴다 —
    /// 속도는 이 오브젝트의 실제 이동량(클라이언트는 NetworkTransform 이 옮겨 준다),
    /// 상태는 <see cref="NetworkEnemyAgent.State"/>(복제값), 대상 위치는 <see cref="SceneTargetProvider"/>.
    /// 물기 판정 거리·간격은 실제 피해(PlayerData)와 같은 <see cref="EnemyAttackSettings"/> 를 쓴다.
    /// </para>
    /// <para>
    /// 이동 재생 속도: 실제 이동 속도 ÷ 클립 고유 속도(실측 Walk 1.31·Run 1.75 m/s)를 <c>MoveSpeed</c> 로 넘겨,
    /// 어느 속도에서도 발이 미끄러지지 않게 다리를 그만큼 빨리 움직인다.
    /// Idle 을 이동 블렌드에 섞지 않는다 — 8초짜리 Idle 이 섞이면 블렌드 주기가 길어져 걸음이 몇 배 느려진다.
    /// </para>
    /// <para>
    /// 높이: 내비메시는 바닥보다 조금 위에 구워진다(튜토리얼 씬 7.8cm). 그 차이만 천천히 맞춘다 —
    /// 프레임마다 발 정점을 따라가면 걸음마다 몸이 들썩였다. 발 자체는 휴머노이드 Foot IK 가 잡는다.
    /// </para>
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Pawntom/Enemy/Enemy Animation View")]
    public sealed class EnemyAnimationView : MonoBehaviour
    {
        private static readonly int LocomotionHash = Animator.StringToHash("Locomotion");
        private static readonly int MoveSpeedHash = Animator.StringToHash("MoveSpeed");
        private static readonly int AttackHash = Animator.StringToHash("Attack");
        private static readonly int BreachHash = Animator.StringToHash("Breach");

        // 이 안에 닫힌 문을 마주하고 멈춰 있으면 부수는 중이다(m).
        private const float BreachReach = 2.4f;

        [SerializeField] private Animator animator;

        [Tooltip("보이는 모델. 내비메시와 실제 바닥의 높이 차만큼 위아래로만 옮긴다")]
        [SerializeField] private Transform modelRoot;

        [Tooltip("속도 추종 빠르기(1/초). 클수록 걷기↔달리기 전환이 빠르다")]
        [SerializeField, Min(0f)] private float speedSmoothing = 8f;

        [Tooltip("Walk 클립을 1배속으로 틀 때 몸이 나아가는 속도(m/s). 실측값. 크게 하면 다리가 느려진다")]
        [SerializeField, Min(0.1f)] private float walkClipSpeed = 1.31f;

        [Tooltip("Run 클립을 1배속으로 틀 때 몸이 나아가는 속도(m/s). 실측값. 크게 하면 다리가 느려진다")]
        [SerializeField, Min(0.1f)] private float runClipSpeed = 1.75f;

        [Tooltip("발밑 바닥을 찾는 최대 거리(m). 이보다 바닥이 멀면(공중·계단 끝) 맞추지 않는다")]
        [SerializeField, Min(0.01f)] private float groundSearchDistance = 0.4f;

        [Tooltip("쫓다가 닫힌 문을 만나면 어깨로 들이받아 부순다(브루투스). 끄면 그 동작을 쓰지 않는다")]
        [SerializeField] private bool breaksDoors;

        private bool _breaching;

        private EnemyAgent _agent;
        private NetworkEnemyAgent _network;
        private PlayerLocomotionModel _model;
        private float _topSpeed;    // 가장 빠른 이동(추격). 순간이동한 프레임의 값이 튀지 않게 막는다
        private float _shownSpeed;  // 재생 배율에 쓰는, 부드럽게 따라가는 실제 속도
        private Vector3 _lastPosition;
        private bool _hasLast;
        private float _attackCooldown;
        private bool _wasStunned;

        /// <summary>
        /// 바닥 보정 위에 더 올릴 높이(월드 m). 깡충 뛰기 같은 연출이 쓴다.
        /// 모델 위치는 LateUpdate 에서 이 뷰가 정하므로, 다른 곳에서 직접 옮기면 같은 프레임에 덮어써진다.
        /// </summary>
        public float ExtraLift { get; set; }

        /// <summary>이 뷰가 높이를 정하는 모델. 없으면 null.</summary>
        public Transform ModelRoot
        {
            get { return modelRoot; }
        }

        private Vector3 _modelHome;
        private float _soleLocalY;
        private float _groundOffset;
        private readonly RaycastHit[] _hits = new RaycastHit[8];

        private void Awake()
        {
            _agent = GetComponent<EnemyAgent>();
            _network = GetComponent<NetworkEnemyAgent>();

            float patrolSpeed = _agent != null ? _agent.Settings.Movement.PatrolSpeed : 2f;
            _topSpeed = _agent != null ? _agent.Settings.Movement.ChaseSpeed : 4f;

            float walkSpeed = EnemyGait.TopWalkSpeed(patrolSpeed, walkClipSpeed);
            float runSpeed = EnemyGait.FullRunSpeed(_topSpeed, walkSpeed, runClipSpeed);
            _model = new PlayerLocomotionModel(walkSpeed, runSpeed, speedSmoothing, 0f, float.MaxValue);

            if (animator != null)
            {
                // 이동은 NavMeshAgent·NetworkTransform 이 한다. 클립이 몸을 끌고 가면 안 된다.
                animator.applyRootMotion = false;
            }

            if (modelRoot != null)
            {
                _modelHome = modelRoot.localPosition;
            }

            // 프리팹에서 발바닥을 몸통 기준 -baseOffset(=내비메시 높이)에 맞춰 두었다.
            UnityEngine.AI.NavMeshAgent navAgent = GetComponent<UnityEngine.AI.NavMeshAgent>();
            _soleLocalY = navAgent != null ? -navAgent.baseOffset : 0f;
        }

        private void OnEnable()
        {
            _hasLast = false;
            _groundOffset = 0f;
        }

        private bool _pauseFrozen;
        private float _animatorSpeedBeforePause = 1f;

        /// <summary>월드 일시정지 동안 애니메이션도 멈춘다(물기 도중이면 그 자세로 굳는다).</summary>
        private void ApplyWorldPause()
        {
            bool paused = GameWorldPause.IsPaused;

            if (paused == _pauseFrozen || animator == null)
            {
                return;
            }

            _pauseFrozen = paused;

            if (paused)
            {
                _animatorSpeedBeforePause = animator.speed;
                animator.speed = 0f;
            }
            else
            {
                animator.speed = _animatorSpeedBeforePause;
                // 멈춘 동안 이동량이 0 이었으므로 위치 기준을 다시 잡아 복귀 순간 속도가 튀지 않게 한다.
                _hasLast = false;
            }
        }

        private void Update()
        {
            ApplyWorldPause();

            if (_pauseFrozen)
            {
                return;
            }

            float deltaTime = Time.deltaTime;

            if (deltaTime <= 0f)
            {
                return;
            }

            UpdateLocomotion(deltaTime);
            UpdateBreach();
            UpdateAttack(deltaTime);
        }

        private void UpdateBreach()
        {
            if (!breaksDoors || animator == null)
            {
                return;
            }

            // 부수는 중인지는 상태 권한만 안다. 다른 피어는 눈에 보이는 것으로 판단한다 —
            // 쫓던 적이 닫힌 문을 마주하고 멈춰 섰다면 부수는 중이다. 네트워크 값을 하나 더 쓰지 않으려는 것이다.
            bool known = _network == null || _network.HasStateAuthority;
            bool breaching = known ? _agent != null && _agent.IsBreachingDoor : FacesClosedDoor();

            if (breaching != _breaching)
            {
                _breaching = breaching;
                animator.SetBool(BreachHash, breaching);
            }
        }

        private bool FacesClosedDoor()
        {
            if (CurrentState() != EnemyState.Chase || _shownSpeed > (_breaching ? 1.2f : 0.5f))
            {
                return false;
            }

            IReadOnlyList<IEnemyDoorway> doors = EnemyDoorways.All;

            for (int i = 0; i < doors.Count; i++)
            {
                if (doors[i].IsPassable)
                {
                    continue;
                }

                Vector3 through = doors[i].Through;
                Vector3 offset = doors[i].Center - transform.position;
                offset.y = 0f;
                float ahead = Vector3.Dot(offset, through);
                float beside = (offset - through * ahead).magnitude;

                if (Mathf.Abs(ahead) <= BreachReach && beside <= doors[i].HalfWidth &&
                    Vector3.Dot(transform.forward, through * Mathf.Sign(ahead)) > 0.7f)
                {
                    return true;
                }
            }

            return false;
        }

        private void LateUpdate()
        {
            MatchGroundHeight(Time.deltaTime);
        }

        private void UpdateLocomotion(float deltaTime)
        {
            Vector3 position = transform.position;

            if (!_hasLast)
            {
                _lastPosition = position;
                _hasLast = true;
                return;
            }

            float dx = position.x - _lastPosition.x;
            float dz = position.z - _lastPosition.z;
            _lastPosition = position;

            if (animator == null)
            {
                return;
            }

            float horizontalSpeed = Mathf.Sqrt(dx * dx + dz * dz) / deltaTime;
            _model.Tick(horizontalSpeed, 0f, true, deltaTime);

            // 걸음걸이(_model)와 같은 빠르기로 따라간다. 뛰기에 다다른 뒤에도 실제 속도를 알아야 다리가 몸과 맞는다.
            float follow = speedSmoothing > 0f ? 1f - Mathf.Exp(-speedSmoothing * deltaTime) : 1f;
            _shownSpeed += (Mathf.Min(horizontalSpeed, _topSpeed) - _shownSpeed) * follow;

            // K-9 기준 순찰 속도면 Walk 1.5배, 추격 속도면 Run 2.2배 — 다리 움직임이 실제 이동과 맞는다.
            float locomotion = _model.Locomotion;
            animator.SetFloat(LocomotionHash, locomotion);
            animator.SetFloat(MoveSpeedHash, EnemyGait.Playback(_shownSpeed, locomotion, walkClipSpeed, runClipSpeed));
        }

        /// <summary>
        /// 추격 중 공격 거리 안에 플레이어가 있으면 공격 간격마다 물기 동작을 낸다.
        /// 닿는지는 실제 피해와 같은 <see cref="EnemyContactDamage.IsWithinReach"/> 로 보고, 벽 너머면 물지 않는다.
        /// 한 번 문 뒤 멈춰 있는(스턴) 동안은 물기 동작을 내지 않는다 — 예전에는 피해 없이 무는 모션만 반복됐다.
        /// </summary>
        private void UpdateAttack(float deltaTime)
        {
            bool stunned = CurrentlyStunned();

            // 스턴이 시작되는 순간, 아직 재생되지 않은 물기 트리거를 지운다(멈춘 뒤 한 번 더 무는 모습 방지).
            if (stunned && !_wasStunned && animator != null)
            {
                animator.ResetTrigger(AttackHash);
            }

            _wasStunned = stunned;

            if (_attackCooldown > 0f)
            {
                _attackCooldown -= deltaTime;
                return;
            }

            if (animator == null || _agent == null || !EnemyActionGate.CanBite(CurrentState(), stunned))
            {
                return;
            }

            SceneTargetProvider provider = SceneTargetProvider.Instance;

            if (provider == null)
            {
                return;
            }

            EnemyAttackSettings attack = _agent.Settings.Attack;
            EnemyAttacker self = new EnemyAttacker(
                transform.position, attack.Range, attack.Damage, attack.CooldownSeconds, _agent.BodyBelowPivot);
            IReadOnlyList<Transform> targets = provider.Targets;

            for (int i = 0; i < targets.Count; i++)
            {
                Transform target = targets[i];

                // 감지되지 않는 자리(천장 덕트 등)의 대상에게는 무는 시늉을 하지 않는다.
                if (target == null || EnemyBlindZone.IsHidden(target.position))
                {
                    continue;
                }

                if (EnemyContactDamage.IsWithinReach(self, target.position, EnemyContactDamage.DefaultVerticalTolerance, out _) &&
                    !EnemySightOcclusion.IsBlocked(self.Position, _agent.EyePosition, target))
                {
                    animator.SetTrigger(AttackHash);
                    _attackCooldown = attack.CooldownSeconds;
                    return;
                }
            }
        }

        private EnemyState CurrentState()
        {
            if (_network != null && _network.Object != null && _network.Object.IsValid)
            {
                return _network.State;
            }

            return _agent != null ? _agent.State : EnemyState.Patrol;
        }

        /// <summary>스턴 중인가. 네트워크 적은 복제값(클라이언트도 같은 모습), 로컬 적은 EnemyAgent 값.</summary>
        private bool CurrentlyStunned()
        {
            if (_network != null && _network.Object != null && _network.Object.IsValid)
            {
                return _network.IsStunned;
            }

            return _agent != null && _agent.IsStunned;
        }

        /// <summary>
        /// 발바닥 기준 높이(내비메시)와 발밑 실제 바닥(적·플레이어·트리거 제외)의 차이만큼 모델을 옮긴다.
        /// 애니메이션과 무관한 값이라 걸음마다 들썩이지 않는다. 계단·턱은 천천히 따라간다. 할당 없음.
        /// </summary>
        private void MatchGroundHeight(float deltaTime)
        {
            if (modelRoot == null || deltaTime <= 0f)
            {
                return;
            }

            float soleY = transform.TransformPoint(0f, _soleLocalY, 0f).y;
            Vector3 origin = new Vector3(transform.position.x, soleY + 0.5f, transform.position.z);
            int count = Physics.RaycastNonAlloc(origin, Vector3.down, _hits, 0.5f + groundSearchDistance, ~0, QueryTriggerInteraction.Ignore);

            float best = float.MaxValue;

            for (int i = 0; i < count; i++)
            {
                Collider hitCollider = _hits[i].collider;

                if (hitCollider == null || hitCollider is CharacterController ||
                    hitCollider.GetComponentInParent<EnemyAgent>() != null)
                {
                    continue;
                }

                best = Mathf.Min(best, _hits[i].distance);
            }

            float target = best < float.MaxValue ? Mathf.Clamp(0.5f - best, -groundSearchDistance, groundSearchDistance) : 0f;
            _groundOffset = Mathf.Lerp(_groundOffset, target, 1f - Mathf.Exp(-6f * deltaTime));

            Transform parent = modelRoot.parent;
            float parentScale = parent != null ? Mathf.Max(0.0001f, parent.lossyScale.y) : 1f;
            modelRoot.localPosition = _modelHome + Vector3.up * ((_groundOffset + ExtraLift) / parentScale);
        }
    }
}
