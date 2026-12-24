using UnityEngine;

namespace Pawntom.Enemy.Core
{
    /// <summary>
    /// 프레임마다 나아가는 내비 시뮬레이션을 틱마다 움직이는 몸으로 옮기는 규칙.
    /// <para>
    /// 프레임과 틱은 박자가 달라, 틱마다 시뮬레이션 위치를 그대로 베끼면 어떤 틱은 두 프레임치, 어떤 틱은 한 프레임치를 움직여
    /// 걸음이 떨린다. 그래서 속도만큼 먼저 나아가고, 시뮬레이션과의 차이는 조금씩 좁힌다.
    /// </para>
    /// </summary>
    public static class EnemyTickMotion
    {
        /// <summary>한 틱에 좁히는 차이의 비율.</summary>
        public const float FollowShare = 0.3f;

        /// <summary>이보다 벌어지면 순간이동한 것이다. 미끄러져 따라가지 않고 바로 맞춘다.</summary>
        public const float SnapDistance = 1f;

        // 이보다 느리면 어느 쪽을 보는지 속도로 알 수 없다.
        private const float MinTurnSpeed = 0.1f;

        public static Vector3 Advance(Vector3 body, Vector3 simulated, Vector3 velocity, float deltaTime)
        {
            Vector3 predicted = body + velocity * deltaTime;
            Vector3 gap = simulated - predicted;

            return gap.sqrMagnitude > SnapDistance * SnapDistance ? simulated : predicted + gap * FollowShare;
        }

        /// <summary>나아가는 쪽으로 돌린다. 위아래로는 기울지 않는다.</summary>
        public static Quaternion Turn(Quaternion body, Vector3 velocity, float degreesPerSecond, float deltaTime)
        {
            velocity.y = 0f;

            if (velocity.sqrMagnitude < MinTurnSpeed * MinTurnSpeed)
            {
                return body;
            }

            return Quaternion.RotateTowards(body, Quaternion.LookRotation(velocity, Vector3.up), degreesPerSecond * deltaTime);
        }
    }
}
