using System;

namespace Pawntom.Stage
{
    /// <summary>
    /// 양쪽으로 갈라져 벽 속으로 들어가는 문짝 하나의 움직임(순수 계산).
    /// <para>
    /// 문짝은 문틀 안쪽으로 미끄러져 들어간다. 벽이 짧아 문짝이 다 들어갈 자리가 없으면, 벽 끝에 닿은 만큼 폭을 줄여
    /// 옆방으로 삐져나오지 않게 한다. 줄어드는 동안에도 보이는 쪽 끝은 다른 문짝과 같은 속도로 움직인다.
    /// </para>
    /// </summary>
    public static class SlidingDoorMotion
    {
        /// <summary>폭 배율의 하한. 0 이면 노멀이 망가진다.</summary>
        public const float MinScale = 0.02f;

        /// <summary>0(닫힘)~1(열림)을 향해 이번 프레임만큼 나아간 값.</summary>
        public static float Advance(float current, bool open, float openSeconds, float closeSeconds, float deltaTime)
        {
            float step = Math.Max(0f, deltaTime) / Math.Max(0.01f, open ? openSeconds : closeSeconds);
            return open ? Math.Min(1f, current + step) : Math.Max(0f, current - step);
        }

        /// <summary>천천히 움직이기 시작해 부드럽게 멈춘다.</summary>
        public static float Ease(float t)
        {
            t = Math.Min(1f, Math.Max(0f, t));
            return t * t * (3f - 2f * t);
        }

        /// <summary>문 가운데가 0, 문틀이 <paramref name="width"/> 인 축에서 문짝의 위치와 폭 배율을 구한다.</summary>
        /// <param name="width">닫혔을 때 문짝 폭(가운데에서 문틀까지, m)</param>
        /// <param name="pocket">문틀 바깥으로 벽이 이어지는 길이(m)</param>
        /// <param name="eased">0 = 닫힘, 1 = 열림</param>
        /// <param name="inner">문짝의 가운데 쪽 끝 위치</param>
        /// <param name="scale">폭 배율(1 = 원래 폭)</param>
        public static void Evaluate(float width, float pocket, float eased, out float inner, out float scale)
        {
            width = Math.Max(0.01f, width);
            inner = width * Math.Min(1f, Math.Max(0f, eased));

            float outer = Math.Min(inner + width, width + Math.Max(0f, pocket));
            scale = Math.Max(MinScale, (outer - inner) / width);
        }
    }
}
