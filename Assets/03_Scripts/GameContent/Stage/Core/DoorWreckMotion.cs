using System;

namespace Pawntom.Stage
{
    /// <summary>
    /// 들이받힌 문이 불룩해지고, 부서져 날아간 조각이 바닥에 멈추는 규칙. 화면 연출일 뿐 충돌·동기화는 없다.
    /// 조각마다 "어디에 멈출지"를 먼저 정하고 거기에 닿게 던진다 — 그래야 벽이나 전시물 속에 박히지 않는다.
    /// </summary>
    public static class DoorWreckMotion
    {
        private const float Gravity = 9.81f;

        // 부서지기 직전까지 맞은 문의 한가운데가 밀려 나오는 거리(m)와 그 둘레로 줄어드는 범위(m).
        private const float MaxBulge = 0.34f;
        private const float BulgeReach = 1.5f;

        // 충돌 직후의 떨림: 초당 감쇠, 초당 각도(rad).
        private const float ShakeDamping = 8f;
        private const float ShakeSpeed = 38f;

        /// <summary>바닥에 닿은 뒤 미끄러지는 시간 상수(초). 던지는 속도도 이 값으로 정한다.</summary>
        public const float SlideSeconds = 0.16f;

        /// <summary>몇 번 맞았는지에 따라 부딪힌 자리에서 distance 만큼 떨어진 조각이 밀려 나오는 거리(m).</summary>
        public static float Bulge(float distance, int hits, int durability)
        {
            if (hits <= 0 || durability <= 1)
            {
                return 0f;
            }

            float share = Math.Min(1f, hits / (float)(durability - 1));
            float ratio = distance / BulgeReach;
            return MaxBulge * share * (float)Math.Exp(-ratio * ratio);
        }

        /// <summary>충돌 뒤 떨림. 부딪힌 순간 1 이고 진동하며 0 으로 잦아든다.</summary>
        public static float Shake(float secondsSinceHit)
        {
            return secondsSinceHit < 0f
                ? 0f
                : (float)(Math.Exp(-ShakeDamping * secondsSinceHit) * Math.Cos(ShakeSpeed * secondsSinceHit));
        }

        /// <summary>높이 startHeight 에서 upSpeed 로 던져진 조각이 restHeight 에 닿기까지의 시간(초).</summary>
        public static float FallSeconds(float startHeight, float upSpeed, float restHeight)
        {
            float drop = Math.Max(0f, startHeight - restHeight);
            return (upSpeed + (float)Math.Sqrt(upSpeed * upSpeed + 2f * Gravity * drop)) / Gravity;
        }

        /// <summary>날아가는 동안의 높이. 바닥에 닿으면 한 번 작게 튀고 멈춘다.</summary>
        public static float Height(float startHeight, float upSpeed, float restHeight, float seconds)
        {
            float fall = FallSeconds(startHeight, upSpeed, restHeight);

            if (seconds < fall)
            {
                return startHeight + upSpeed * seconds - 0.5f * Gravity * seconds * seconds;
            }

            float after = seconds - fall;
            return restHeight + 0.07f * (float)(Math.Exp(-9f * after) * Math.Abs(Math.Sin(16f * after)));
        }

        /// <summary>
        /// 멈출 자리까지 나아간 비율(0~1). 공중에서는 고르게 가고, 바닥에 닿으면 미끄러지며 멈춘다.
        /// </summary>
        public static float Travel(float fallSeconds, float seconds)
        {
            float whole = fallSeconds + SlideSeconds;

            if (seconds <= fallSeconds)
            {
                return Math.Max(0f, seconds) / whole;
            }

            return (fallSeconds + SlideSeconds * (1f - (float)Math.Exp(-(seconds - fallSeconds) / SlideSeconds))) / whole;
        }

        /// <summary>처음 자세에서 누운 자세로 돌아간 비율(0~1). 바닥에 닿을 때 거의 다 누워 있다.</summary>
        public static float Turned(float fallSeconds, float seconds)
        {
            float t = Math.Max(0f, Math.Min(1f, seconds / Math.Max(0.01f, fallSeconds + 0.12f)));
            return t * t * (3f - 2f * t);
        }

        /// <summary>모든 조각이 멈췄다고 봐도 되는 시간(초).</summary>
        public static float RestSeconds(float longestFallSeconds)
        {
            return longestFallSeconds + 0.9f;
        }
    }
}
