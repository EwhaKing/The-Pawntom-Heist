using System;

namespace Pawntom.Stage
{
    /// <summary>경보 중 조명 하나의 상태. 둘 다 0~1.</summary>
    public readonly struct AlarmLight
    {
        /// <summary>평소 조명이 남아 있는 정도.</summary>
        public readonly float Normal;

        /// <summary>붉은 비상 조명의 밝기.</summary>
        public readonly float Red;

        public AlarmLight(float normal, float red)
        {
            Normal = normal;
            Red = red;
        }
    }

    /// <summary>
    /// 맵 경보의 시간표(엔진 비의존). 경보가 시작된 자리에서부터 조명이 차례로 꺼지고, 잠깐 어두웠다가
    /// 붉은 비상등으로 바뀌어 사이렌에 맞춰 밝아졌다 어두워진다.
    /// 모든 피어가 "경보가 울린 뒤 흐른 시간"만으로 같은 그림을 계산하므로 따로 동기화하지 않는다.
    /// </summary>
    public static class AlarmLightRule
    {
        /// <summary>사이렌이 한 번 우는 길이(초). 녹음(alarm_loop)의 박자와 같다.</summary>
        public const float SirenSeconds = 2.75f;

        /// <summary>조명이 꺼진 뒤 사이렌이 울리기 시작할 때까지(초).</summary>
        public const float SirenDelaySeconds = 0.5f;

        /// <summary>경보등이 한 바퀴 도는 시간(초). 빛줄기가 앞뒤로 둘이라 한 바퀴에 두 번 훑는다.</summary>
        public const float TurnSeconds = 2.4f;

        private const float WaveMetersPerSecond = 40f;
        private const float MaxWaveSeconds = 2.2f;

        private const float CutSeconds = 0.07f;
        private const float DarkSeconds = 0.42f;
        private const float RiseSeconds = 0.8f;

        // 사이렌은 길게 올라가고 짧게 떨어진다. 빛도 같은 모양으로 숨 쉰다.
        private const float PulseRisePart = 0.78f;
        private const float PulseMin = 0.45f;

        // 처음에는 크게 흔들리다가, 도망치는 동안 눈이 피로하지 않게 잦아든다.
        private const float CalmPulseMin = 0.74f;
        private const float CalmAfterSeconds = 9f;
        private const float CalmSeconds = 5f;

        private const float LoudSeconds = 7f;
        private const float QuietenSeconds = 4f;
        private const float QuietSirenLevel = 0.3f;

        /// <summary>경보가 시작된 자리에서 <paramref name="distance"/> 만큼 떨어진 조명이 꺼지기까지의 시간(초).</summary>
        public static float WaveDelay(float distance)
        {
            return Math.Min(MaxWaveSeconds, Math.Max(0f, distance) / WaveMetersPerSecond);
        }

        /// <summary>경보가 울린 지 <paramref name="elapsed"/> 초일 때 조명 하나의 상태.</summary>
        public static AlarmLight At(float elapsed, float distance)
        {
            float since = elapsed - WaveDelay(distance);

            if (since <= 0f)
            {
                return new AlarmLight(1f, 0f);
            }

            if (since < DarkSeconds)
            {
                return new AlarmLight(Math.Max(0f, 1f - since / CutSeconds), 0f);
            }

            return new AlarmLight(0f, Smooth((since - DarkSeconds) / RiseSeconds) * Pulse(elapsed));
        }

        /// <summary>경보가 잦아드는 동안의 상태. 붉은 등이 먼저 꺼지고, 그다음 평소 조명이 켜진다.</summary>
        /// <param name="light">경보가 계속 울리고 있었다면의 상태.</param>
        /// <param name="progress">잦아든 정도(0~1).</param>
        public static AlarmLight Ending(AlarmLight light, float progress)
        {
            return progress <= 0f
                ? light
                : new AlarmLight(
                    Math.Max(light.Normal, Smooth(progress * 2f - 1f)),
                    light.Red * (1f - Smooth(progress * 2f)));
        }

        /// <summary>사이렌에 맞춘 밝기(0~1). 시간이 지나면 덜 흔들린다.</summary>
        public static float Pulse(float elapsed)
        {
            float phase = SirenPhase(elapsed);
            float wave = phase < PulseRisePart
                ? Smooth(phase / PulseRisePart)
                : 1f - Smooth((phase - PulseRisePart) / (1f - PulseRisePart));
            float min = PulseMin + (CalmPulseMin - PulseMin) * Smooth((elapsed - CalmAfterSeconds) / CalmSeconds);
            return min + (1f - min) * wave;
        }

        /// <summary>사이렌 한 번의 어디쯤인가(0~1). 울리기 전에는 0.</summary>
        public static float SirenPhase(float elapsed)
        {
            float t = (elapsed - SirenDelaySeconds) / SirenSeconds;
            return t <= 0f ? 0f : t - (float)Math.Floor(t);
        }

        /// <summary>사이렌의 크기(0~1). 처음에는 크게, 그 뒤로는 말소리와 발소리가 들리게 물러난다.</summary>
        public static float SirenLevel(float elapsed)
        {
            if (elapsed < SirenDelaySeconds)
            {
                return 0f;
            }

            return 1f + (QuietSirenLevel - 1f) * Clamp01((elapsed - LoudSeconds) / QuietenSeconds);
        }

        /// <summary>경보등 거울의 각도(도, 0~360).</summary>
        public static float BeaconAngle(float elapsed, float offsetDegrees)
        {
            float turns = elapsed / TurnSeconds + offsetDegrees / 360f;
            return (turns - (float)Math.Floor(turns)) * 360f;
        }

        /// <summary>
        /// 벽에 달린 경보등이 방을 훑는 빛. 빛줄기 둘 가운데 방 쪽을 향한 하나만 빛으로 낸다.
        /// </summary>
        /// <param name="angle">거울의 각도(도).</param>
        /// <param name="yaw">벽에서 똑바로 나온 방향을 0 으로 한 빛의 방향(-90~90도).</param>
        /// <returns>빛의 세기(0~1). 벽과 나란해지면 0 이 되어, 다음 빛줄기로 넘어가는 순간이 보이지 않는다.</returns>
        public static float Sweep(float angle, out float yaw)
        {
            float half = angle % 180f;

            if (half < 0f)
            {
                half += 180f;
            }

            yaw = half - 90f;
            return Smooth((float)Math.Sin(half * Math.PI / 180.0) * 1.6f - 0.18f);
        }

        /// <summary>0→1 로 부드럽게 올라가는 곡선(범위 밖은 0 또는 1).</summary>
        public static float Smooth(float t)
        {
            float k = Clamp01(t);
            return k * k * (3f - 2f * k);
        }

        private static float Clamp01(float value)
        {
            return value < 0f ? 0f : value > 1f ? 1f : value;
        }
    }
}
