using UnityEngine;

namespace Pawntom.Enemy.Core
{
    /// <summary>
    /// 이동 속도에 어울리는 걸음걸이(걷기·뛰기)의 경계와 재생 배율.
    /// <para>
    /// 순찰이면 걷기, 추격이면 뛰기로 나누면 순찰이 빠른 적(브루투스 10m/s)은 걷기를 4배속으로 돌려도 몸을 따라가지 못해
    /// 다리만 파닥거리며 미끄러진다. 그래서 상태가 아니라 "그 속도를 어느 동작으로 낼 수 있는가" 로 나눈다.
    /// </para>
    /// </summary>
    public static class EnemyGait
    {
        /// <summary>한 동작을 이 배속까지 돌린다. 더 빨라야 하면 다음 동작으로 넘어간다.</summary>
        public const float ComfortablePlayback = 2.2f;

        /// <summary>멈추는 중(Idle 로 넘어가는 짧은 순간)에 다리가 거의 멈춰 보이지 않게 받치는 아래쪽 한계.</summary>
        public const float MinPlayback = 0.6f;

        /// <summary>다리가 보이지 않을 만큼 빨라지지 않게 막는 위쪽 한계.</summary>
        public const float MaxPlayback = 4f;

        // 걷기와 뛰기의 경계가 같은 값이 되면 섞는 비율을 구할 수 없다.
        private const float MinBlendRange = 0.5f;

        /// <summary>걷기만으로 다니는 가장 빠른 속도. 순찰 속도가 이보다 느리면 순찰 속도다.</summary>
        public static float TopWalkSpeed(float patrolSpeed, float walkClipSpeed)
        {
            return Mathf.Min(patrolSpeed, walkClipSpeed * ComfortablePlayback);
        }

        /// <summary>온전히 뛰는 동작이 되는 속도. 그 사이에서는 걷기와 뛰기를 섞는다.</summary>
        public static float FullRunSpeed(float chaseSpeed, float topWalkSpeed, float runClipSpeed)
        {
            return Mathf.Max(topWalkSpeed + MinBlendRange, Mathf.Min(chaseSpeed, runClipSpeed * ComfortablePlayback));
        }

        /// <summary>재생 배율 = 지금 속도 ÷ 지금 섞인 동작이 1배속일 때 나아가는 속도. 이 값이면 발이 미끄러지지 않는다.</summary>
        /// <param name="locomotion">0 서기, 1 걷기, 2 뛰기.</param>
        public static float Playback(float speed, float locomotion, float walkClipSpeed, float runClipSpeed)
        {
            float clipSpeed = Mathf.Lerp(walkClipSpeed, runClipSpeed, Mathf.Clamp01(locomotion - 1f));
            return Mathf.Clamp(speed / clipSpeed, MinPlayback, MaxPlayback);
        }
    }
}
