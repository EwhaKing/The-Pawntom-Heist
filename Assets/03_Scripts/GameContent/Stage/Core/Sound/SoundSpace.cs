using System;

namespace Pawntom.Stage
{
    /// <summary>거리와 벽이 소리를 줄이는 규칙.</summary>
    public static class SoundSpace
    {
        /// <summary>막힌 것이 없을 때의 고음 한계(Hz). 필터를 끈 것과 같다.</summary>
        public const float OpenCutoff = 22000f;

        /// <summary>
        /// 거리에 따른 크기(0~1). <paramref name="near"/> 안에서는 그대로, 멀어질수록 자연스럽게 줄다가
        /// <paramref name="far"/> 에서 정확히 0이 된다(뚝 끊기는 지점이 없다).
        /// </summary>
        public static float Gain(float distance, float near, float far)
        {
            if (distance <= near)
            {
                return 1f;
            }

            if (distance >= far || far <= near)
            {
                return 0f;
            }

            float t = (distance - near) / (far - near);
            return near / distance * (1f - t * t);
        }

        /// <summary>사이에 낀 벽 수에 따른 크기 배율. 닫힌 문 너머의 발소리는 작지만 들린다.</summary>
        public static float WallGain(int walls)
        {
            return walls <= 0 ? 1f : walls == 1 ? 0.45f : walls == 2 ? 0.24f : 0.14f;
        }

        /// <summary>사이에 낀 벽 수에 따른 고음 한계(Hz). 벽 너머는 둔하게 들린다.</summary>
        public static float WallCutoff(int walls)
        {
            return walls <= 0 ? OpenCutoff : walls == 1 ? 1500f : walls == 2 ? 800f : 520f;
        }
    }

    /// <summary>한 공간의 울림.</summary>
    public readonly struct RoomEcho
    {
        /// <summary>울림이 사라지기까지의 시간(초).</summary>
        public readonly float DecaySeconds;

        /// <summary>울림의 크기(dB, 0 이하).</summary>
        public readonly float LevelDecibels;

        /// <summary>벽에 처음 부딪쳐 돌아오기까지의 시간(초).</summary>
        public readonly float FirstReflectionSeconds;

        private const float SpeedOfSound = 343f;
        private const float SmallRoom = 1.6f;  // 벽까지의 평균 거리(m): 복도 끝, 좁은 방
        private const float LargeRoom = 11f;   // 큰 전시실

        public RoomEcho(float decaySeconds, float levelDecibels, float firstReflectionSeconds)
        {
            DecaySeconds = decaySeconds;
            LevelDecibels = levelDecibels;
            FirstReflectionSeconds = firstReflectionSeconds;
        }

        /// <summary>금속 덕트 속: 짧고 센 울림.</summary>
        public static RoomEcho Duct
        {
            get { return new RoomEcho(0.75f, -8f, 0.004f); }
        }

        /// <summary>사방 벽까지의 평균 거리로 울림을 정한다. 넓은 돌 전시실은 길게, 작은 방은 짧게 울린다.</summary>
        public static RoomEcho FromMeanDistance(float meters)
        {
            float t = Math.Min(1f, Math.Max(0f, (meters - SmallRoom) / (LargeRoom - SmallRoom)));
            return new RoomEcho(
                0.5f + 1.6f * t,
                -19f + 7f * t,
                Math.Min(0.06f, Math.Max(0.004f, 2f * meters / SpeedOfSound)));
        }
    }
}
