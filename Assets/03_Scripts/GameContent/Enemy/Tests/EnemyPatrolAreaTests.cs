using System.Collections.Generic;
using NUnit.Framework;
using Pawntom.Enemy.Core;
using UnityEngine;

namespace Pawntom.Enemy.Tests
{
    /// <summary>반경 순찰(브루투스)의 지점 뽑기와 도는 순서. 내비메시 없이 규칙만 본다.</summary>
    public sealed class EnemyPatrolAreaTests
    {
        [Test]
        [Description("후보는 전부 반경 안이고, 바깥쪽을 충분히 넓게 덮는다")]
        public void Candidates_StayInsideRadius_AndCoverAllSides()
        {
            Vector3 center = new Vector3(10f, 2f, -5f);
            List<Vector3> points = new List<Vector3>();

            for (int seed = 1; seed <= 50; seed++)
            {
                EnemyPatrolArea.FillCandidates(center, 20f, new EnemyRandomSequence(seed), points);
                Assert.AreEqual(EnemyPatrolArea.OuterCount + EnemyPatrolArea.InnerCount, points.Count);

                bool[] quarters = new bool[4];
                float farthest = 0f;

                for (int i = 0; i < points.Count; i++)
                {
                    Vector3 offset = points[i] - center;
                    Assert.AreEqual(0f, offset.y, 0.0001f, "높이는 중심과 같다");
                    Assert.LessOrEqual(offset.magnitude, 20.001f, "반경 밖 지점: 씨앗 " + seed);
                    farthest = Mathf.Max(farthest, offset.magnitude);
                    quarters[(offset.x >= 0f ? 1 : 0) + (offset.z >= 0f ? 2 : 0)] = true;
                }

                Assert.GreaterOrEqual(farthest, 14f, "반경의 바깥쪽까지 나가야 한다");
                CollectionAssert.DoesNotContain(quarters, false, "네 방향을 모두 돌아야 한다: 씨앗 " + seed);
            }
        }

        [Test]
        [Description("반경이 0 이면 후보가 없다 — 브루투스가 제자리를 지키게 하는 설정이다")]
        public void Candidates_ZeroRadius_IsEmpty()
        {
            List<Vector3> points = new List<Vector3> { Vector3.one };
            EnemyPatrolArea.FillCandidates(Vector3.zero, 0f, NeutralEnemyRandom.Instance, points);
            Assert.AreEqual(0, points.Count);
        }

        [Test]
        [Description("간격 판정은 수평 거리만 본다")]
        public void IsSpaced_ComparesHorizontalDistance()
        {
            List<Vector3> chosen = new List<Vector3> { new Vector3(0f, 0f, 0f) };
            Assert.IsFalse(EnemyPatrolArea.IsSpaced(chosen, new Vector3(3f, 9f, 0f), 6f));
            Assert.IsTrue(EnemyPatrolArea.IsSpaced(chosen, new Vector3(6.1f, 0f, 0f), 6f));
            Assert.IsTrue(EnemyPatrolArea.IsSpaced(new List<Vector3>(), Vector3.zero, 6f));
        }

        [Test]
        [Description("도는 순서는 모든 지점을 한 번씩만 들르고 처음 지점을 맨 앞에 둔다")]
        public void OrderLoop_VisitsEveryPointOnce_StartingAtFirst()
        {
            List<Vector3> points = new List<Vector3>();
            List<int> order = new List<int>();

            for (int seed = 1; seed <= 30; seed++)
            {
                EnemyPatrolArea.FillCandidates(Vector3.zero, 20f, new EnemyRandomSequence(seed), points);
                int first = seed % points.Count;
                EnemyPatrolArea.OrderLoop(Lengths(points), points.Count, first, order);

                Assert.AreEqual(first, order[0]);
                Assert.AreEqual(points.Count, new HashSet<int>(order).Count);
                Assert.AreEqual(points.Count, order.Count);
            }
        }

        [Test]
        [Description("섞어 넣은 원 위의 지점은 원을 따라 도는 순서로 풀린다 — 홀을 가로질러 왔다 갔다 하지 않는다")]
        public void OrderLoop_PointsOnCircle_FollowTheCircle()
        {
            int[] shuffled = { 3, 7, 0, 5, 2, 6, 1, 4 };
            List<Vector3> points = new List<Vector3>();

            for (int i = 0; i < shuffled.Length; i++)
            {
                float angle = shuffled[i] * Mathf.PI * 2f / shuffled.Length;
                points.Add(new Vector3(Mathf.Cos(angle) * 10f, 0f, Mathf.Sin(angle) * 10f));
            }

            List<int> order = new List<int>();
            EnemyPatrolArea.OrderLoop(Lengths(points), points.Count, 0, order);

            float side = 2f * 10f * Mathf.Sin(Mathf.PI / shuffled.Length);

            for (int i = 0; i < order.Count; i++)
            {
                float step = Vector3.Distance(points[order[i]], points[order[(i + 1) % order.Count]]);
                Assert.AreEqual(side, step, 0.01f, "옆 지점으로만 이어져야 한다");
            }
        }

        [Test]
        [Description("지점이 없거나 하나뿐이어도 멈추지 않고 끝난다")]
        public void OrderLoop_HandlesTinyInputs()
        {
            List<int> order = new List<int> { 9 };
            EnemyPatrolArea.OrderLoop(new float[0, 0], 0, 0, order);
            Assert.AreEqual(0, order.Count);

            EnemyPatrolArea.OrderLoop(new float[1, 1], 1, 5, order);
            CollectionAssert.AreEqual(new[] { 0 }, order);
        }

        private static float[,] Lengths(IReadOnlyList<Vector3> points)
        {
            float[,] lengths = new float[points.Count, points.Count];

            for (int i = 0; i < points.Count; i++)
            {
                for (int j = 0; j < points.Count; j++)
                {
                    lengths[i, j] = Vector3.Distance(points[i], points[j]);
                }
            }

            return lengths;
        }
    }
}
