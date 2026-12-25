using System.Collections.Generic;
using Pawntom.Enemy.Core;
using UnityEngine;
using UnityEngine.AI;

namespace Pawntom.Enemy.Adapters
{
    /// <summary>
    /// <see cref="EnemyPatrolArea"/> 가 뽑은 후보를 실제로 걸어갈 수 있는 웨이포인트로 바꾼다.
    /// <para>스폰할 때 한 번만 부른다. 경로를 여러 번 계산하므로 매 틱 부르지 않는다.</para>
    /// </summary>
    public static class NavMeshPatrolArea
    {
        // 후보가 벽이나 전시대 속에 떨어지면 이 거리 안의 바닥으로 옮긴다.
        private const float SampleDistance = 3f;

        // 이보다 높거나 낮은 표면은 다른 층이다.
        private const float MaxHeightDifference = 1.5f;

        // 이보다 먼 두 지점은 이어 돌 일이 없다. 길을 재지 않고 어림값을 쓴다(맵 전체 순찰은 지점이 40개쯤이라 쌍이 천 개 가까이 된다).
        private const float PairDistance = 28f;
        private const float RoughDetour = 1.6f;

        // 걸어서 반경의 이 배를 넘으면 벽 너머다. 거기까지 돌아가느라 맡은 구역을 비우게 되므로 뺀다.
        private const float DetourRatio = 2f;

        /// <summary>
        /// center 둘레 radius 안에서 걸어갈 수 있는 지점을 골라 한 바퀴 도는 순서로 돌려준다.
        /// 갈 곳이 없으면 빈 목록이다 — 받은 쪽은 제자리를 지키면 된다.
        /// </summary>
        /// <param name="safeZone">들어가면 안 되는 구역(본부). null 이면 보지 않는다.</param>
        /// <param name="pathOffset">길이를 잴 내비 표면까지의 거리. 문을 여는 적은 문이 없는 표면에서 잰다. 보통은 0.</param>
        public static List<Vector3> Build(
            Vector3 center, float radius, IEnemyRandom random, IEnemySafeZone safeZone, Vector3 pathOffset = default(Vector3))
        {
            List<Vector3> points = new List<Vector3>(EnemyPatrolArea.OuterCount + EnemyPatrolArea.InnerCount);
            NavMeshHit hit;

            if (radius <= 0f || !NavMesh.SamplePosition(center, out hit, SampleDistance, NavMesh.AllAreas))
            {
                return points;
            }

            Vector3 origin = hit.position;
            NavMeshPath path = new NavMeshPath();
            List<Vector3> candidates = new List<Vector3>(points.Capacity);
            EnemyPatrolArea.FillCandidates(origin, radius, random, candidates);

            int first = 0;
            float nearest = float.MaxValue;

            for (int i = 0; i < candidates.Count; i++)
            {
                if (!NavMesh.SamplePosition(candidates[i], out hit, SampleDistance, NavMesh.AllAreas) ||
                    Mathf.Abs(hit.position.y - origin.y) > MaxHeightDifference ||
                    (safeZone != null && safeZone.Contains(hit.position)) ||
                    !EnemyPatrolArea.IsSpaced(points, hit.position, EnemyPatrolArea.MinSpacing(radius)))
                {
                    continue;
                }

                float walk = WalkLength(origin + pathOffset, hit.position + pathOffset, path);

                if (walk > radius * DetourRatio)
                {
                    continue;
                }

                if (walk < nearest)
                {
                    nearest = walk;
                    first = points.Count;
                }

                points.Add(hit.position);
            }

            return Arrange(points, first, path, pathOffset);
        }

        private static List<Vector3> Arrange(List<Vector3> points, int first, NavMeshPath path, Vector3 pathOffset)
        {
            int count = points.Count;
            float[,] lengths = new float[count, count];

            for (int i = 0; i < count; i++)
            {
                for (int j = i + 1; j < count; j++)
                {
                    float straight = Vector3.Distance(points[i], points[j]);
                    lengths[i, j] = lengths[j, i] = straight > PairDistance
                        ? straight * RoughDetour
                        : WalkLength(points[i] + pathOffset, points[j] + pathOffset, path);
                }
            }

            List<int> order = new List<int>(count);
            EnemyPatrolArea.OrderLoop(lengths, count, first, order);

            List<Vector3> route = new List<Vector3>(count);

            for (int i = 0; i < order.Count; i++)
            {
                route.Add(points[order[i]]);
            }

            return route;
        }

        // 끝까지 걸어갈 수 없으면 아주 먼 곳으로 친다. 무한대를 쓰면 빼고 더하는 비교가 깨진다.
        private static float WalkLength(Vector3 from, Vector3 to, NavMeshPath path)
        {
            const float Unreachable = 10000f;

            if (!NavMesh.CalculatePath(from, to, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete)
            {
                return Unreachable;
            }

            Vector3[] corners = path.corners;
            float length = 0f;

            for (int i = 1; i < corners.Length; i++)
            {
                length += Vector3.Distance(corners[i - 1], corners[i]);
            }

            return length;
        }
    }
}
