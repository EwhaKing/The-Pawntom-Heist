using System;

namespace Pawntom.Stage
{
    /// <summary>한 걸음의 길이. 빨리 달릴수록 보폭이 넓어진다.</summary>
    public readonly struct Stride
    {
        public readonly float WalkSpeed;
        public readonly float WalkLength;
        public readonly float RunSpeed;
        public readonly float RunLength;

        public Stride(float walkSpeed, float walkLength, float runSpeed, float runLength)
        {
            WalkSpeed = walkSpeed;
            WalkLength = walkLength;
            RunSpeed = runSpeed;
            RunLength = runLength;
        }

        /// <summary>이 속도로 움직일 때 한 걸음에 나아가는 거리(m).</summary>
        public float LengthAt(float speed)
        {
            float t = RunSpeed > WalkSpeed ? (speed - WalkSpeed) / (RunSpeed - WalkSpeed) : 1f;
            return WalkLength + (RunLength - WalkLength) * Math.Min(1f, Math.Max(0f, t));
        }
    }

    /// <summary>
    /// 이동한 거리를 발소리로 바꾼다. 시간이 아니라 거리로 세기 때문에, 짐이 무거워 느려지면 발소리도 저절로 느려진다.
    /// </summary>
    public struct StepCounter
    {
        /// <summary>이보다 느리면 걷는 것이 아니라 밀리거나 떠는 것으로 본다(m/s).</summary>
        public const float MinSpeed = 0.25f;

        // 다음 발이 닿기까지 온 몫(0~1).
        private float _progress;

        /// <summary>이번 프레임의 이동을 더한다. 발이 닿았으면 true.</summary>
        /// <param name="distance">이번 프레임에 수평으로 움직인 거리(m)</param>
        /// <param name="deltaTime">이번 프레임의 길이(초)</param>
        /// <param name="grounded">발이 바닥에 있는가</param>
        public bool Advance(float distance, float deltaTime, bool grounded, in Stride stride)
        {
            float speed = deltaTime > 0f ? distance / deltaTime : 0f;

            if (!grounded || speed < MinSpeed)
            {
                // 멈췄다 다시 걸으면 반 걸음 만에 첫 발이 닿는다.
                _progress = 0.5f;
                return false;
            }

            _progress += distance / Math.Max(0.05f, stride.LengthAt(speed));

            if (_progress < 1f)
            {
                return false;
            }

            // 프레임이 길어 여러 걸음을 건너뛰었어도 소리는 한 번만 낸다.
            _progress -= (float)Math.Floor(_progress);
            return true;
        }
    }

    /// <summary>반복 동작에서 정해진 순간(발이 닿는 때)을 지났는지 센다.</summary>
    public static class CyclePhase
    {
        /// <summary>
        /// 재생 위치가 <paramref name="before"/> 에서 <paramref name="after"/> 로 가는 동안 주기의
        /// <paramref name="phase"/>(0~1) 지점을 지났는가. 재생 위치는 되감기지 않고 계속 커지는 값이다.
        /// </summary>
        public static bool Crossed(float before, float after, float phase)
        {
            return after > before && Math.Floor(after - phase) > Math.Floor(before - phase);
        }
    }
}
