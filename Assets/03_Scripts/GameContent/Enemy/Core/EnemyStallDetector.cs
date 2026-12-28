using UnityEngine;

namespace Pawntom.Enemy.Core
{
    /// <summary>
    /// 이동 중인데 제자리인 상태를 알아챈다.
    /// <para>
    /// 기준 위치에서 일정 거리 이상 벗어나면 "나아갔다"로 보고 기준을 옮긴다. 벽에 대고 떨거나 다른 적과
    /// 밀고 밀리는 작은 흔들림은 기준 거리를 넘지 못하므로 진전으로 치지 않는다.
    /// </para>
    /// 두뇌가 필드로 하나만 들고 재사용한다. 할당하지 않는다.
    /// </summary>
    public sealed class EnemyStallDetector
    {
        private Vector3 _anchor;
        private float _timer;

        /// <summary>기준 위치를 지금 위치로 옮기고 시간을 되돌린다. 새 이동 명령을 낼 때마다 부른다.</summary>
        public void Restart(Vector3 position)
        {
            _anchor = position;
            _timer = 0f;
        }

        /// <summary>진전 없이 <paramref name="stallSeconds"/> 가 지났으면 true.</summary>
        /// <param name="stallSeconds">막힌 것으로 볼 시간(초). 0 이하면 판정하지 않는다.</param>
        /// <param name="minProgress">이만큼(m, 수평) 움직여야 나아간 것으로 본다.</param>
        public bool Advance(float deltaTime, Vector3 position, float stallSeconds, float minProgress)
        {
            if (stallSeconds <= 0f)
            {
                return false;
            }

            float dx = position.x - _anchor.x;
            float dz = position.z - _anchor.z;

            if (dx * dx + dz * dz > minProgress * minProgress)
            {
                Restart(position);
                return false;
            }

            _timer += deltaTime;
            return _timer >= stallSeconds;
        }
    }
}
