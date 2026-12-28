using System.Collections.Generic;
using UnityEngine;

namespace Pawntom.Enemy.Core
{
    /// <summary>
    /// 그려 둔 경로 없이 "이 반경 안을 넓게 돈다" 는 순찰(브루투스)을 웨이포인트 목록으로 바꾸는 규칙.
    /// <para>
    /// 어디를 후보로 볼지와 어떤 순서로 돌지만 안다. 걸을 수 있는 곳인지, 걸어서 몇 m 인지는 부르는 쪽이 알려 준다 —
    /// 그래서 내비메시 없이 단독으로 검증된다(DIP).
    /// 지점에서 기다리고 두리번거리고 막히면 건너뛰는 일은 <see cref="EnemyPatrolCursor"/> 와 두뇌가 하던 그대로다.
    /// </para>
    /// </summary>
    public static class EnemyPatrolArea
    {
        /// <summary>바깥 고리의 지점 수. 반경을 넓게 훑는 것은 이쪽이다.</summary>
        public const int OuterCount = 8;

        /// <summary>안쪽 고리의 지점 수. 바깥만 돌면 한가운데가 빈다.</summary>
        public const int InnerCount = 4;

        /// <summary>이보다 넓으면 고리 두 개로는 빈 곳이 너무 많다. 같은 간격의 고리를 여러 겹 두른다.</summary>
        public const float WideRadius = 30f;

        /// <summary>넓은 순찰에서 지점 사이의 간격(m). 방 하나에 하나쯤 놓이는 크기다.</summary>
        public const float WideSpacing = 14f;

        // 고리 안에서 각도를 흔드는 폭(한 칸 대비). 1 이면 옆 칸까지 넘어가 지점이 몰린다.
        private const float AngleJitter = 0.6f;

        // 순서를 다듬는 횟수의 상한. 지점이 12개뿐이라 보통 두세 번이면 더 줄어들지 않는다.
        private const int MaxPasses = 16;

        // 이보다 적게 줄어드는 맞바꿈은 하지 않는다. 부동소수점 오차로 같은 두 순서를 오가지 않게 한다.
        private const float MinGain = 0.01f;

        /// <summary>
        /// center 둘레의 후보 지점을 채운다. 전부 반경 안이고 높이는 center 와 같다.
        /// 시작 각도를 난수로 정하므로 판마다 도는 길이 달라진다.
        /// </summary>
        public static void FillCandidates(Vector3 center, float radius, IEnemyRandom random, List<Vector3> result)
        {
            result.Clear();

            if (radius <= 0f)
            {
                return;
            }

            float turn = random.Next01() * 360f;

            if (radius > WideRadius)
            {
                AddWideRings(center, radius, turn, random, result);
                return;
            }

            AddRing(center, radius * 0.7f, radius, OuterCount, turn, random, result);
            AddRing(center, radius * 0.3f, radius * 0.55f, InnerCount, turn, random, result);
        }

        /// <summary>지점끼리 떨어져야 하는 최소 거리(m).</summary>
        public static float MinSpacing(float radius)
        {
            return radius > WideRadius ? WideSpacing * 0.7f : radius * 0.3f;
        }

        /// <summary>이미 고른 지점들과 수평으로 spacing 이상 떨어져 있으면 true. 같은 자리를 두 번 들르지 않게 한다.</summary>
        public static bool IsSpaced(IReadOnlyList<Vector3> chosen, Vector3 candidate, float spacing)
        {
            float limit = spacing * spacing;

            for (int i = 0; i < chosen.Count; i++)
            {
                Vector3 offset = chosen[i] - candidate;
                offset.y = 0f;

                if (offset.sqrMagnitude < limit)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// 모든 지점을 한 번씩 들러 처음으로 돌아오는 짧은 순서를 만든다.
        /// 가까운 곳부터 이은 뒤, 엇갈리는 두 구간을 뒤집어 가며 줄인다(2-opt).
        /// </summary>
        /// <param name="lengths">지점 사이를 걷는 거리. 대칭이어야 한다.</param>
        /// <param name="count">쓸 지점 수. lengths 의 앞쪽 count 개만 본다.</param>
        /// <param name="first">처음 들를 지점의 번호. 순서의 맨 앞에 남는다.</param>
        /// <param name="order">결과. 지점 번호가 도는 순서대로 담긴다.</param>
        public static void OrderLoop(float[,] lengths, int count, int first, List<int> order)
        {
            order.Clear();

            if (count <= 0)
            {
                return;
            }

            order.Add(Mathf.Clamp(first, 0, count - 1));

            while (order.Count < count)
            {
                int from = order[order.Count - 1];
                int best = -1;

                for (int i = 0; i < count; i++)
                {
                    if (!order.Contains(i) && (best < 0 || lengths[from, i] < lengths[from, best]))
                    {
                        best = i;
                    }
                }

                order.Add(best);
            }

            for (int pass = 0; pass < MaxPasses && Shorten(lengths, order); pass++)
            {
            }
        }

        // 0번은 움직이지 않는다 — 처음 들를 지점이다. 하나라도 줄였으면 true.
        private static bool Shorten(float[,] lengths, List<int> order)
        {
            bool changed = false;
            int count = order.Count;

            for (int i = 1; i < count - 1; i++)
            {
                for (int k = i + 1; k < count; k++)
                {
                    int before = order[i - 1];
                    int after = order[(k + 1) % count];
                    float now = lengths[before, order[i]] + lengths[order[k], after];
                    float flipped = lengths[before, order[k]] + lengths[order[i], after];

                    if (flipped < now - MinGain)
                    {
                        order.Reverse(i, k - i + 1);
                        changed = true;
                    }
                }
            }

            return changed;
        }

        private static void AddWideRings(Vector3 center, float radius, float turn, IEnemyRandom random, List<Vector3> result)
        {
            for (float ring = WideSpacing * 0.5f; ring <= radius; ring += WideSpacing)
            {
                int count = Mathf.Max(3, Mathf.RoundToInt(2f * Mathf.PI * ring / WideSpacing));
                float spread = WideSpacing * 0.25f;
                AddRing(center, ring - spread, Mathf.Min(radius, ring + spread), count, turn + ring * 11f, random, result);
            }
        }

        private static void AddRing(
            Vector3 center, float near, float far, int count, float turn, IEnemyRandom random, List<Vector3> result)
        {
            float step = 360f / count;

            for (int i = 0; i < count; i++)
            {
                float angle = (turn + (i + random.Next01() * AngleJitter) * step) * Mathf.Deg2Rad;
                float distance = Mathf.Lerp(near, far, random.Next01());
                result.Add(center + new Vector3(Mathf.Sin(angle) * distance, 0f, Mathf.Cos(angle) * distance));
            }
        }
    }
}
