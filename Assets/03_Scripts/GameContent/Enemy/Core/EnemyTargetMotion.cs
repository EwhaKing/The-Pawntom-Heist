using UnityEngine;

namespace Pawntom.Enemy.Core
{
    /// <summary>
    /// 본 좌표들의 변화로 대상이 <b>어느 쪽으로 가고 있었는지</b>를 기억한다(수평 성분만).
    /// 시야를 놓친 뒤 갈 곳을 추정하는 유일한 근거다. 보지 않은 동안의 실제 위치는 모른다.
    /// <para>두뇌가 필드로 하나만 들고 재사용한다. 할당하지 않는다.</para>
    /// </summary>
    public sealed class EnemyTargetMotion
    {
        // 관측이 이보다 오래 끊겼으면 앞뒤 좌표를 이어 속도를 내지 않는다.
        private const float MaxGapSeconds = 0.5f;

        // 이보다 빠르면 움직인 것이 아니라 다른 대상으로 바뀌었거나 순간이동한 것이다.
        private const float MaxPlausibleSpeed = 30f;

        // 좌표가 틱마다 고르게 들어오지 않아도 방향이 튀지 않게 하는 평활 시간.
        private const float SmoothingSeconds = 0.15f;

        // 이보다 느리면 서 있는 것으로 보고 방향을 말하지 않는다.
        private const float MinDirectionSpeed = 0.5f;

        private bool _hasSample;
        private bool _hasVelocity;
        private Vector3 _lastPosition;
        private Vector3 _velocity;
        private float _secondsSinceSample;

        public void Reset()
        {
            _hasSample = false;
            _hasVelocity = false;
            _velocity = Vector3.zero;
            _secondsSinceSample = 0f;
        }

        /// <summary>매 틱 한 번 부른다. 관측이 없는 틱에도 시간은 흐른다.</summary>
        public void Tick(float deltaTime)
        {
            _secondsSinceSample += deltaTime;
        }

        /// <summary>이번 틱에 확인한 대상 좌표를 넣는다.</summary>
        public void Observe(Vector3 position)
        {
            if (!_hasSample || _secondsSinceSample > MaxGapSeconds)
            {
                Restart(position);
                return;
            }

            if (_secondsSinceSample <= 0f)
            {
                return;
            }

            Vector3 sample = (position - _lastPosition) / _secondsSinceSample;
            sample.y = 0f;

            if (sample.sqrMagnitude > MaxPlausibleSpeed * MaxPlausibleSpeed)
            {
                Restart(position);
                return;
            }

            _velocity = _hasVelocity
                ? Vector3.Lerp(_velocity, sample, _secondsSinceSample / (_secondsSinceSample + SmoothingSeconds))
                : sample;

            _hasVelocity = true;
            _lastPosition = position;
            _secondsSinceSample = 0f;
        }

        /// <summary>마지막으로 확인한 이동 방향(단위 벡터)과 속력. 서 있었거나 모르면 false.</summary>
        public bool TryGetHeading(out Vector3 direction, out float speed)
        {
            speed = _velocity.magnitude;

            if (!_hasVelocity || speed < MinDirectionSpeed)
            {
                direction = Vector3.zero;
                return false;
            }

            direction = _velocity / speed;
            return true;
        }

        private void Restart(Vector3 position)
        {
            _hasSample = true;
            _hasVelocity = false;
            _velocity = Vector3.zero;
            _lastPosition = position;
            _secondsSinceSample = 0f;
        }
    }
}
