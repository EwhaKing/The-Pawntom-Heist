using System.Collections.Generic;

namespace Pawntom.Enemy.Core
{
    /// <summary>
    /// 내비 회피 우선순위 고르기. 값이 같은 두 적이 마주치면 서로 양보하지 못해 겹치므로, 켜져 있는 적끼리는 다른 값을 쓴다.
    /// 할당하지 않는다.
    /// </summary>
    public static class EnemyAvoidancePriority
    {
        public const int Min = 30;
        public const int Max = 68;

        private const int Count = Max - Min + 1;

        // Count(39)와 서로소라 39번 안에 모든 값을 한 번씩 지난다. 먼저 켜진 몇 마리의 값이 서로 멀리 떨어진다.
        private const int Step = 14;

        /// <summary>
        /// <paramref name="used"/> 에 없는 값을 고른다. 모두 쓰이고 있으면(39마리 이상) 개수에 따라 돌려쓴다.
        /// </summary>
        public static int Pick(IReadOnlyList<int> used)
        {
            int usedCount = used == null ? 0 : used.Count;

            for (int i = 0; i < Count; i++)
            {
                int candidate = At(i);

                if (!Contains(used, usedCount, candidate))
                {
                    return candidate;
                }
            }

            return At(usedCount);
        }

        private static int At(int index)
        {
            return Min + index % Count * Step % Count;
        }

        private static bool Contains(IReadOnlyList<int> used, int usedCount, int value)
        {
            for (int i = 0; i < usedCount; i++)
            {
                if (used[i] == value)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
