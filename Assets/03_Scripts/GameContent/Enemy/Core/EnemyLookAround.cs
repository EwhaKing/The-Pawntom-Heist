using UnityEngine;

namespace Pawntom.Enemy.Core
{
    /// <summary>
    /// 멈춰 선 자리에서 좌우를 번갈아 살피는 시선. "어디를 볼지" 만 고르고, 몸을 돌리는 일은 이동 담당이 한다.
    /// <para>
    /// 멈춘 순간의 정면을 기준으로 삼는다 — 도는 중의 정면을 기준으로 삼으면 조금씩 한쪽으로 돌아가 버린다.
    /// </para>
    /// 두뇌가 필드로 하나만 들고 재사용한다. 할당하지 않는다.
    /// </summary>
    public sealed class EnemyLookAround
    {
        // 바라볼 점까지의 거리(m). 방향만 쓰이므로 값 자체에는 의미가 없다.
        private const float LookDistance = 5f;

        private bool _active;
        private Vector3 _baseDirection;
        private float _side;
        private float _yaw;
        private float _holdSeconds;

        /// <summary>다시 움직이기 시작했다. 다음에 멈추면 그때의 정면부터 새로 살핀다.</summary>
        public void Reset()
        {
            _active = false;
        }

        /// <summary>이번 틱에 바라볼 월드 좌표.</summary>
        /// <param name="maxAngle">정면에서 좌우로 트는 최대 각도(도).</param>
        /// <param name="glanceSeconds">한쪽을 보는 평균 시간(초).</param>
        public Vector3 Advance(
            float deltaTime,
            Vector3 position,
            Vector3 forward,
            float maxAngle,
            float glanceSeconds,
            IEnemyRandom random)
        {
            if (!_active)
            {
                _active = true;
                _baseDirection = Flatten(forward);
                _side = random.Next01() < 0.5f ? -1f : 1f;
                PickGlance(maxAngle, glanceSeconds, random);
            }
            else
            {
                _holdSeconds -= deltaTime;

                if (_holdSeconds <= 0f)
                {
                    _side = -_side;
                    PickGlance(maxAngle, glanceSeconds, random);
                }
            }

            float radians = _yaw * Mathf.Deg2Rad;
            float sin = Mathf.Sin(radians);
            float cos = Mathf.Cos(radians);

            Vector3 direction = new Vector3(
                _baseDirection.x * cos + _baseDirection.z * sin,
                0f,
                _baseDirection.z * cos - _baseDirection.x * sin);

            return position + direction * LookDistance;
        }

        private void PickGlance(float maxAngle, float glanceSeconds, IEnemyRandom random)
        {
            _yaw = _side * maxAngle * (0.5f + 0.5f * random.Next01());
            _holdSeconds = glanceSeconds * (0.75f + 0.5f * random.Next01());
        }

        private static Vector3 Flatten(Vector3 forward)
        {
            forward.y = 0f;
            return forward.sqrMagnitude < 0.0001f ? Vector3.forward : forward.normalized;
        }
    }
}
