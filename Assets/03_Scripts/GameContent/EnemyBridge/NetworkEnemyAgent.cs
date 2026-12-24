using Fusion;
using Pawntom.Enemy.Authoring;
using Pawntom.Enemy.Core;
using UnityEngine;
using UnityEngine.AI;

namespace Pawntom.EnemyBridge
{
    /// <summary>
    /// 적 한 마리를 네트워크에 얹는 어댑터.
    /// <para>
    /// 하는 일은 <b>권한 분기 하나</b>다 — 두뇌는 StateAuthority 한 곳에서만 돌고,
    /// 나머지 클라이언트는 <c>NetworkTransform</c> 이 넣어 주는 좌표와
    /// 아래 <see cref="ReplicatedState"/> 복제값만 본다.
    /// </para>
    /// <para>
    /// <b>이 클래스에 상태 분기(<c>switch (state)</c>)를 넣지 마라.</b>
    /// 판단은 전부 <see cref="Pawntom.Enemy.Core.EnemyBrain"/> 안에 있다.
    /// 이 파일은 Fusion 타입을 만지므로 <c>Pawntom.Enemy</c> 어셈블리에 들어갈 수 없고,
    /// 따라서 EditMode 로 검증할 수 없다. 판단 로직을 여기로 옮기지 마라.
    /// </para>
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(EnemyAgent))]
    [AddComponentMenu("Pawntom/Enemy/Network Enemy Agent")]
    public sealed class NetworkEnemyAgent : NetworkBehaviour
    {
        // 권한이 없는 쪽이 보는 값. 권한자가 매 틱 두뇌의 상태로 덮어쓴다.
        [Networked] private EnemyState ReplicatedState { get; set; }

        // 한 번 문 뒤 멈춰 있는가(스턴). 스턴은 상태 권한(Host)의 EnemyAgent 에만 있어서, 클라이언트가 물기 연출을 끄려면 복제가 필요하다.
        [Networked] private NetworkBool ReplicatedStunned { get; set; }

        private EnemyAgent _agent;
        private NavMeshAgent _navMeshAgent;

        /// <summary>
        /// 이 개체의 현재 상태. 권한이 있으면 두뇌 값, 없으면 복제값이다.
        /// </summary>
        public EnemyState State
        {
            get
            {
                if (_agent == null)
                {
                    return ReplicatedState;
                }

                return HasStateAuthority ? _agent.State : ReplicatedState;
            }
        }

        /// <summary>
        /// 스턴(한 번 문 뒤 멈춤) 중인가. 권한이 있으면 EnemyAgent 값, 없으면 복제값이다.
        /// </summary>
        public bool IsStunned
        {
            get
            {
                if (_agent != null && HasStateAuthority)
                {
                    return _agent.IsStunned;
                }

                return ReplicatedStunned;
            }
        }

        /// <summary>
        /// 부품을 캐싱하고 <see cref="EnemyAgent"/> 의 자체 틱을 내린다.
        /// <para>
        /// <b><see cref="Spawned"/> 가 아니라 여기여야 한다.</b> <c>Spawned</c> 는 첫 <c>Update</c>
        /// 보다 늦게 올 수 있고, 그 사이 프레임에서 클라이언트가 두뇌를 한 번이라도 돌리면
        /// 복제된 좌표와 어긋나 적이 튄다.
        /// </para>
        /// </summary>
        private void Awake()
        {
            _agent = GetComponent<EnemyAgent>();
            _navMeshAgent = GetComponent<NavMeshAgent>();

            // 발자국을 알아챘을 때 머리 위 느낌표 + 깡충(프리팹을 고치지 않고 스스로 붙인다).
            if (GetComponent<EnemyNoticeCue>() == null)
            {
                gameObject.AddComponent<EnemyNoticeCue>();
            }

            if (_agent != null)
            {
                _agent.SelfTick = false;
            }
        }

        /// <summary>
        /// 권한에 따라 이동 컴포넌트를 가른다.
        /// <para>
        /// 권한이 없는 쪽에서 <c>NavMeshAgent</c> 가 살아 있으면
        /// <c>NetworkTransform</c> 이 넣는 좌표와 서로 밀어내 적이 떨린다. 그래서 꺼 둔다.
        /// NavMesh 가 구워지지 않은 씬에서도 이 경로는 조용히 넘어간다 — 예외를 만들지 않는다.
        /// </para>
        /// </summary>
        public override void Spawned()
        {
            if (HasStateAuthority)
            {
                WarpToSpawnPosition();
                TakeOverPose();
                return;
            }

            if (_navMeshAgent != null)
            {
                _navMeshAgent.enabled = false;
            }
        }

        /// <summary>
        /// 권한자의 NavMeshAgent 를 스폰 좌표로 옮긴다.
        /// </summary>
        private void WarpToSpawnPosition()
        {
            if (_navMeshAgent == null || !_navMeshAgent.enabled)
            {
                return;
            }

            // Fusion 기본 프로바이더가 위치 없이 Instantiate 하므로 에이전트가 프리팹 원점에서 먼저 만들어지고,
            // 그 뒤 트랜스폼만 스폰 좌표로 옮겨져서 Warp 가 필요하다.
            Vector3 position = transform.position;
            if (!_navMeshAgent.Warp(position))
            {
                Debug.LogWarning($"[NetworkEnemyAgent] Warp 실패 — 스폰 위치가 NavMesh 밖일 수 있음: {name} {position}", this);
            }
        }

        /// <summary>
        /// 권한자만 두뇌에 시간을 흘려보내고, 그 결과 상태를 복제한다.
        /// <para>
        /// <c>Time.deltaTime</c> 이 아니라 <see cref="NetworkRunner.DeltaTime"/> 을 쓴다 —
        /// Fusion 의 시간 기준은 렌더 프레임이 아니라 틱이다.
        /// </para>
        /// </summary>
        public override void FixedUpdateNetwork()
        {
            if (!HasStateAuthority)
            {
                return;
            }

            if (_agent == null)
            {
                return;
            }

            RestoreTickPose();

            // 대사·연출이 떠 있는 동안은 두뇌도 이동도 멈춘다. 두뇌만 안 돌리면 NavMeshAgent 가 목적지를 향해 계속 걷는다.
            if (GameWorldPause.IsPaused)
            {
                SetMotionFrozen(true);
                ReplicatedStunned = _agent.IsStunned;
                return;
            }

            // 일시정지가 풀려도 스턴이 남아 있으면 계속 세워 둔다. 예전에는 여기서 무조건 풀어,
            // 스턴 중에 대사가 떴다 사라지면 두뇌는 멈춘 채 몸만 예전 목적지로 걸어갔다.
            SetMotionFrozen(EnemyActionGate.ShouldHoldMotion(false, _agent.IsStunned));

            _agent.Tick(Runner.DeltaTime);
            AdvanceTickPose(Runner.DeltaTime);
            ReplicatedState = _agent.State;
            ReplicatedStunned = _agent.IsStunned;

            if (_agent.Brain != null)
            {
                ReplicatedNoticeCount = _agent.Brain.TraceNoticeCount;
                ReplicatedSpotCount = _agent.Brain.SpotNoticeCount;
            }
        }

        // ── 권한자의 몸 ──
        // NavMeshAgent 는 프레임마다 나아가고, NetworkTransform 은 틱 사이의 프레임마다 화면용 보간 좌표를 트랜스폼에 써넣는다.
        // 에이전트에게 트랜스폼을 맡기면 그 보간 좌표에서 다시 출발하므로, 프레임이 틱(초당 64)보다 많을수록 실제 속도가 떨어졌다
        // (설정 2m/s 가 120FPS 에서 1.1, 240FPS 에서 0.6). 그래서 에이전트는 계산만 하고, 몸은 틱마다 여기서 옮긴다.
        private bool _drivesPose;
        private Vector3 _tickPosition;
        private Quaternion _tickRotation;

        private void TakeOverPose()
        {
            if (_agent == null || _navMeshAgent == null || !_navMeshAgent.enabled || !_navMeshAgent.isOnNavMesh)
            {
                return;
            }

            _navMeshAgent.updatePosition = false;
            _tickPosition = _navMeshAgent.nextPosition; // 몸 높이(baseOffset)가 이미 들어 있다
            _tickRotation = transform.rotation;
            _drivesPose = true;
            _agent.Teleported += AdoptPose;
        }

        public override void Despawned(NetworkRunner runner, bool hasState)
        {
            if (_drivesPose && _agent != null)
            {
                _agent.Teleported -= AdoptPose;
            }

            _drivesPose = false;
        }

        private void AdoptPose(Quaternion rotation)
        {
            _tickPosition = _navMeshAgent.nextPosition;
            _tickRotation = rotation;
            transform.SetPositionAndRotation(_tickPosition, _tickRotation);
        }

        /// <summary>화면용으로 보간된 좌표가 아니라 지난 틱의 좌표에서 이어 간다. 두뇌의 감지·거리도 이 좌표로 잰다.</summary>
        private void RestoreTickPose()
        {
            if (_drivesPose)
            {
                transform.SetPositionAndRotation(_tickPosition, _tickRotation);
            }
        }

        private void AdvanceTickPose(float deltaTime)
        {
            if (!_drivesPose || !_navMeshAgent.enabled || !_navMeshAgent.isOnNavMesh)
            {
                return;
            }

            Vector3 velocity = _navMeshAgent.velocity;
            _tickPosition = EnemyTickMotion.Advance(_tickPosition, _navMeshAgent.nextPosition, velocity, deltaTime);

            // 에이전트에게 회전이 맡겨져 있으면 나아가는 쪽으로 돌리고, 조준·두리번 중이면 두뇌가 방금 돌려 놓은 그대로 둔다.
            _tickRotation = _navMeshAgent.updateRotation
                ? EnemyTickMotion.Turn(_tickRotation, velocity, _navMeshAgent.angularSpeed, deltaTime)
                : transform.rotation;

            transform.SetPositionAndRotation(_tickPosition, _tickRotation);
        }

        // 플레이어를 직접 발견한 횟수(빨간 느낌표용).
        [Networked] private int ReplicatedSpotCount { get; set; }

        public int SpotNoticeCount
        {
            get
            {
                if (HasStateAuthority && _agent != null && _agent.Brain != null)
                {
                    return _agent.Brain.SpotNoticeCount;
                }

                return ReplicatedSpotCount;
            }
        }

        // 발자국을 알아챈 횟수. 모든 피어의 느낌표 연출이 이 숫자의 증가를 보고 같은 순간에 뜬다.
        [Networked] private int ReplicatedNoticeCount { get; set; }

        public int TraceNoticeCount
        {
            get
            {
                if (HasStateAuthority && _agent != null && _agent.Brain != null)
                {
                    return _agent.Brain.TraceNoticeCount;
                }

                return ReplicatedNoticeCount;
            }
        }

        private bool _motionFrozen;

        /// <summary>
        /// NavMeshAgent 를 세웠다 풀어 준다. 경로와 목적지는 그대로 두므로 풀리면 하던 걸음을 이어 간다.
        /// </summary>
        private void SetMotionFrozen(bool frozen)
        {
            if (_motionFrozen == frozen)
            {
                return;
            }

            _motionFrozen = frozen;

            if (_navMeshAgent == null || !_navMeshAgent.enabled || !_navMeshAgent.isOnNavMesh)
            {
                return;
            }

            _navMeshAgent.isStopped = frozen;

            if (frozen)
            {
                _navMeshAgent.velocity = Vector3.zero;
            }
        }
    }
}
