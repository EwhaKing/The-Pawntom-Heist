using System.Collections.Generic;
using UnityEngine;

namespace Pawntom.Enemy.Core
{
    /// <summary>꺾인 길이 어느 닫힌 문을 처음 지나는지 찾는 규칙. 위에서 본 평면에서만 잰다.</summary>
    public static class EnemyDoorRoute
    {
        // 길이 문틀에 바짝 붙어 지나가도 그 문으로 본다.
        private const float EdgeMargin = 0.3f;

        public static bool TryFindFirstClosed(
            IReadOnlyList<Vector3> corners, int count, IReadOnlyList<IEnemyDoorway> doors, out EnemyDoorCrossing crossing)
        {
            crossing = default(EnemyDoorCrossing);

            for (int i = 1; i < count; i++)
            {
                Vector3 from = corners[i - 1];
                Vector3 to = corners[i];
                float nearest = float.MaxValue;

                for (int d = 0; d < doors.Count; d++)
                {
                    IEnemyDoorway door = doors[d];
                    float along;

                    if (door == null || door.IsPassable || !TryCross(from, to, door, out along) || along >= nearest)
                    {
                        continue;
                    }

                    nearest = along;
                    Vector3 through = Flat(door.Through).normalized;
                    crossing.Door = door;
                    crossing.Point = Vector3.Lerp(from, to, along);
                    crossing.Direction = Vector3.Dot(Flat(to - from), through) >= 0f ? through : -through;
                }

                if (nearest < float.MaxValue)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// 문 앞에 서는 자리. 문짝 가장자리가 아니라 몸이 다 들어오는 안쪽에 선다.
        /// </summary>
        public static Vector3 StandPoint(EnemyDoorCrossing crossing, float distance, float bodyMargin)
        {
            Vector3 side = Vector3.Cross(Vector3.up, crossing.Direction);
            float lateral = Vector3.Dot(Flat(crossing.Point - crossing.Door.Center), side);
            float limit = Mathf.Max(0f, crossing.Door.HalfWidth - bodyMargin);
            Vector3 onDoor = crossing.Point + side * (Mathf.Clamp(lateral, -limit, limit) - lateral);

            return onDoor - crossing.Direction * distance;
        }

        private static bool TryCross(Vector3 from, Vector3 to, IEnemyDoorway door, out float along)
        {
            along = 0f;
            Vector3 through = Flat(door.Through).normalized;
            Vector3 center = Flat(door.Center);
            float start = Vector3.Dot(Flat(from) - center, through);
            float end = Vector3.Dot(Flat(to) - center, through);

            // 같은 쪽에서 시작해 같은 쪽에서 끝나면 지나지 않는다.
            if (start >= 0f == end >= 0f)
            {
                return false;
            }

            along = start / (start - end);
            Vector3 point = Vector3.Lerp(Flat(from), Flat(to), along);
            return Mathf.Abs(Vector3.Dot(point - center, Vector3.Cross(Vector3.up, through))) <= door.HalfWidth + EdgeMargin;
        }

        private static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v;
        }
    }
}
