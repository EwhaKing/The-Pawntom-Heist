using System.Collections.Generic;
using UnityEngine;

namespace Pawntom.Enemy.Adapters
{
    /// <summary>
    /// 불이 꺼진 구역 목록. 적의 눈(<see cref="SightPerceptionSource"/>)이 대상을 볼 때, 적이나 대상 중 하나라도
    /// 어두운 구역 안에 있으면 시야 거리를 <see cref="SightRangeMultiplier"/> 배로 줄인다(GAME_DESIGN §1 암전 플레이).
    /// <para>
    /// 적 모듈은 전등이 무엇인지 모른다. 바깥(본부 전등 <c>ControllableLight</c>)이 꺼질 때 <see cref="SetDark"/> 로 구역을 등록하고,
    /// 켜질 때 <see cref="Clear"/> 한다. 시야 판정은 호스트에서 하지만, 전등 상태는 모든 피어에 동기화되므로 어디서 등록해도 같다.
    /// </para>
    /// </summary>
    public static class EnemyDarkness
    {
        /// <summary>어두운 곳에서의 시야 거리 배율(1 = 그대로). 바꾸려면 여기만 고친다.</summary>
        public const float SightRangeMultiplier = 0.5f;

        private struct DarkArea
        {
            public Bounds Box;
            public System.Func<Vector3, bool> ContainsXZ;
        }

        private static readonly Dictionary<object, DarkArea> DarkAreas = new Dictionary<object, DarkArea>(8);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            DarkAreas.Clear();
        }

        /// <summary>어두운 구역이 하나라도 있는가.</summary>
        public static bool Any
        {
            get { return DarkAreas.Count > 0; }
        }

        /// <summary>
        /// <paramref name="owner"/> 의 구역을 어둡게 등록한다(이미 있으면 범위를 갱신).
        /// <paramref name="containsXZ"/> 를 주면 상자 안에서도 그 판정(방 모양)으로 한 번 더 거른다.
        /// </summary>
        public static void SetDark(object owner, Bounds area, System.Func<Vector3, bool> containsXZ = null)
        {
            if (owner != null)
            {
                DarkAreas[owner] = new DarkArea { Box = area, ContainsXZ = containsXZ };
            }
        }

        /// <summary><paramref name="owner"/> 의 구역을 밝게 되돌린다.</summary>
        public static void Clear(object owner)
        {
            if (owner != null)
            {
                DarkAreas.Remove(owner);
            }
        }

        /// <summary>그 지점이 어두운 구역 안인가(높이는 보지 않는다 — 위에서 본 방 범위만).</summary>
        public static bool IsDark(Vector3 point)
        {
            foreach (KeyValuePair<object, DarkArea> pair in DarkAreas)
            {
                Bounds area = pair.Value.Box;

                if (point.x < area.min.x || point.x > area.max.x || point.z < area.min.z || point.z > area.max.z)
                {
                    continue;
                }

                if (pair.Value.ContainsXZ == null || pair.Value.ContainsXZ(point))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>눈과 대상 위치로 본 시야 거리 배율. 둘 중 하나라도 어두우면 <see cref="SightRangeMultiplier"/>, 아니면 1.</summary>
        public static float RangeMultiplier(Vector3 eye, Vector3 target)
        {
            if (DarkAreas.Count == 0)
            {
                return 1f;
            }

            return IsDark(eye) || IsDark(target) ? SightRangeMultiplier : 1f;
        }
    }
}