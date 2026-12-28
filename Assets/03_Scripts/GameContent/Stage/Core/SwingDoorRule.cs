using System;

namespace Pawntom.Stage
{
    /// <summary>경첩을 축으로 젖혀지는 문의 지금 모습. 방향은 모두 수평 단위 벡터다.</summary>
    public readonly struct SwingDoor
    {
        /// <summary>경첩의 자리.</summary>
        public readonly StageVector Hinge;

        /// <summary>닫혀 있을 때 경첩에서 문 끝으로 뻗은 방향.</summary>
        public readonly StageVector Along;

        /// <summary>문이 열리는 쪽.</summary>
        public readonly StageVector Front;

        /// <summary>경첩에서 문 끝까지의 길이(m).</summary>
        public readonly float Length;

        /// <summary>지금 열린 각도(도).</summary>
        public readonly float Angle;

        /// <summary>다 열렸을 때의 각도(도).</summary>
        public readonly float OpenAngle;

        public SwingDoor(StageVector hinge, StageVector along, StageVector front, float length, float angle, float openAngle)
        {
            Hinge = hinge;
            Along = along;
            Front = front;
            Length = length;
            Angle = angle;
            OpenAngle = openAngle;
        }
    }

    /// <summary>
    /// 열리는 문이 앞에 선 고양이를 뚫고 지나가지 않게 하는 규칙. 문이 앞으로 지나갈 부채꼴 안에 있으면
    /// 문이 닿지 않는 거리까지 곧장 뒤로 물러나게 한다. 옆으로 비키지 않으므로 열린 문 안이 계속 정면에 보인다.
    /// </summary>
    public static class SwingDoorRule
    {
        private const float Clearance = 0.08f;
        private const float Tolerance = 0.002f; // 다 물러난 뒤 계산 오차로 계속 밀지 않게

        /// <summary>
        /// 문을 피해 <see cref="SwingDoor.Front"/> 쪽으로 물러나야 하면 true.
        /// </summary>
        /// <param name="distance">문이 닿지 않는 곳까지 남은 거리(m).</param>
        public static bool TryStepBack(SwingDoor door, StageVector body, float bodyRadius, out float distance)
        {
            float x = body.X - door.Hinge.X;
            float z = body.Z - door.Hinge.Z;
            float along = x * door.Along.X + z * door.Along.Z;
            float front = x * door.Front.X + z * door.Front.Z;
            double reach = Math.Sqrt(x * x + z * z);
            double clear = door.Length + bodyRadius + Clearance;

            if (reach >= clear)
            {
                distance = 0f;
                return false;
            }

            // 정면으로 곧장 물러나 문 끝이 그리는 원을 벗어나는 지점.
            distance = (float)(Math.Sqrt(clear * clear - along * along) - front);

            double at = Math.Atan2(front, along) * 180.0 / Math.PI;
            double half = Math.Asin(Math.Min(1.0, bodyRadius / Math.Max(0.01, reach))) * 180.0 / Math.PI;

            // 문이 이미 지나간 자리(금고 쪽)와 다 열린 문 너머는 그대로 둔다. 거기서는 열린 문이 벽처럼 막아 준다.
            return distance > Tolerance && at + half > door.Angle && at - half < door.OpenAngle;
        }
    }
}
