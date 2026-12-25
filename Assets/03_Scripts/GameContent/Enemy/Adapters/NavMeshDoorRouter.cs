using System.Collections.Generic;
using Pawntom.Enemy.Core;
using UnityEngine;
using UnityEngine.AI;

namespace Pawntom.Enemy.Adapters
{
    /// <summary>
    /// 문을 없는 셈 치고 길을 찾는다.
    /// <para>
    /// 닫힌 문은 <c>NavMeshObstacle</c> 로 내비 표면을 잘라 내므로 평소의 길 찾기로는 문 너머에 닿지 못한다.
    /// 같은 내비 표면을 문이 닿지 않는 아래쪽에 한 벌 더 얹어 두고(doorFreeOffset), 길은 그쪽에서 찾은 뒤 제 높이로 되돌린다.
    /// </para>
    /// </summary>
    public sealed class NavMeshDoorRouter : IEnemyDoorRouter
    {
        // 몸 기준점은 바닥에서 1~1.6m 위에 있고, 대상은 천장 환풍구에 있을 수도 있다.
        private const float SampleRadius = 5f;

        // 대상과 가장 가까운 바닥이 이보다 멀면 몸이 닿지 않는다. NavMeshEnemyMotor 와 같은 값이다.
        private const float ReachHorizontalDistance = 1.5f;

        private readonly NavMeshAgent _agent;
        private readonly Vector3 _offset;
        private readonly IReadOnlyList<IEnemyDoorway> _doors;
        private readonly float _maxReachHeight;
        private readonly NavMeshPath _path = new NavMeshPath();
        private readonly Vector3[] _corners = new Vector3[128];

        public NavMeshDoorRouter(NavMeshAgent agent, Vector3 doorFreeOffset, IReadOnlyList<IEnemyDoorway> doors, float maxReachHeight)
        {
            _agent = agent;
            _offset = doorFreeOffset;
            _doors = doors;
            _maxReachHeight = maxReachHeight;
        }

        public bool TryFindFirstClosed(Vector3 from, Vector3 to, out EnemyDoorCrossing crossing)
        {
            crossing = default(EnemyDoorCrossing);
            NavMeshHit end;

            if (!NavMesh.SamplePosition(to + _offset, out end, SampleRadius, Filter) || !TryPath(from, end.position))
            {
                return false;
            }

            int count = _path.GetCornersNonAlloc(_corners);

            for (int i = 0; i < count; i++)
            {
                _corners[i] -= _offset;
            }

            return EnemyDoorRoute.TryFindFirstClosed(_corners, count, _doors, out crossing);
        }

        public bool CanReach(Vector3 from, Vector3 target, out Vector3 nearest)
        {
            nearest = target;
            NavMeshHit ground;

            if (!NavMesh.SamplePosition(target + _offset, out ground, SampleRadius, Filter))
            {
                nearest = from;
                return false;
            }

            if (!TryPath(from, ground.position) || _path.status != NavMeshPathStatus.PathComplete)
            {
                int count = _path.GetCornersNonAlloc(_corners);
                nearest = count > 0 ? _corners[count - 1] - _offset : from;
                return false;
            }

            Vector3 floor = ground.position - _offset;
            Vector3 gap = target - floor;

            if (gap.y > _maxReachHeight || gap.x * gap.x + gap.z * gap.z > ReachHorizontalDistance * ReachHorizontalDistance)
            {
                nearest = floor;
                return false;
            }

            return true;
        }

        private bool TryPath(Vector3 from, Vector3 shiftedTo)
        {
            NavMeshHit start;
            return NavMesh.SamplePosition(from + _offset, out start, SampleRadius, Filter) &&
                   NavMesh.CalculatePath(start.position, shiftedTo, Filter, _path) &&
                   _path.status != NavMeshPathStatus.PathInvalid;
        }

        private NavMeshQueryFilter Filter
        {
            get
            {
                NavMeshQueryFilter filter = new NavMeshQueryFilter();
                filter.agentTypeID = _agent.agentTypeID;
                filter.areaMask = _agent.areaMask;
                return filter;
            }
        }
    }
}
