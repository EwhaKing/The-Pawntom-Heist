using System.Collections.Generic;
using Pawntom.Enemy.Authoring;
using UnityEngine;

namespace Pawntom.Enemy.Adapters
{
    /// <summary>
    /// 이 컴포넌트가 켜져 있는 씬에서는 벽이 적의 시야·접촉 감지·물기를 막는다.
    /// <para>
    /// 활성 인스턴스가 하나도 없으면 아무것도 막지 않는다 — 튜토리얼처럼 두지 않은 씬의 적은 예전과 똑같이 움직인다.
    /// </para>
    /// <para>
    /// 적의 눈에서 대상의 몸 두 높이(다리·상체)로 레이를 하나씩 쏴 <b>둘 다</b> 막혔을 때만 가려진 것으로 본다.
    /// 낮은 가구 뒤에 서 있으면 상체가 보이므로 가려지지 않는다.
    /// 트리거, 대상 자신, 다른 플레이어, 적은 막는 것으로 치지 않는다. 할당하지 않는다.
    /// </para>
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Pawntom/Enemy/Enemy Sight Occlusion")]
    public sealed class EnemySightOcclusion : MonoBehaviour
    {
        private static readonly List<EnemySightOcclusion> ActiveInstances = new List<EnemySightOcclusion>(2);
        private static readonly RaycastHit[] Hits = new RaycastHit[32];

        [Tooltip("시야를 막는 레이어(벽·닫힌 문)")]
        [SerializeField] private LayerMask _obstacleMask = 1;

        [Tooltip("대상의 발(피벗)에서 다리 쪽 확인 지점까지 높이(m)")]
        [SerializeField, Min(0f)] private float _lowerBodyHeight = 0.4f;

        [Tooltip("대상의 발(피벗)에서 상체 쪽 확인 지점까지 높이(m)")]
        [SerializeField, Min(0f)] private float _upperBodyHeight = 1.2f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            ActiveInstances.Clear();
        }

        /// <summary>
        /// 적과 대상 사이를 벽이 가리는가. 활성 인스턴스가 없으면 늘 false 다.
        /// 레이를 쏘므로 거리·각도 검사를 통과한 대상에만 부른다.
        /// </summary>
        /// <param name="body">적의 몸 중심(피벗). 눈이 벽에 파묻혔는지 확인하는 데 쓴다.</param>
        /// <param name="eye">적의 눈 위치.</param>
        /// <param name="target">대상. 피벗은 발 높이다.</param>
        public static bool IsBlocked(Vector3 body, Vector3 eye, Transform target)
        {
            if (target == null)
            {
                return false;
            }

            for (int i = 0; i < ActiveInstances.Count; i++)
            {
                EnemySightOcclusion instance = ActiveInstances[i];

                if (instance != null && instance.Blocks(body, eye, target))
                {
                    return true;
                }
            }

            return false;
        }

        private bool Blocks(Vector3 body, Vector3 eye, Transform target)
        {
            // 눈은 몸보다 0.5m 앞에 있어, 벽에 붙어 서면 눈이 벽 속에 들어간다. 콜라이더 안에서 시작한 레이는
            // 그 콜라이더에 걸리지 않으므로, 그때는 벽 앞(몸의 세로축)에서 쏜다.
            Vector3 axis = new Vector3(body.x, eye.y, body.z);
            Vector3 origin = HitsObstacle(axis, eye, target) ? axis : eye;
            Vector3 feet = target.position;

            return HitsObstacle(origin, feet + Vector3.up * _upperBodyHeight, target)
                && HitsObstacle(origin, feet + Vector3.up * _lowerBodyHeight, target);
        }

        private bool HitsObstacle(Vector3 from, Vector3 to, Transform target)
        {
            Vector3 delta = to - from;
            float distance = delta.magnitude;

            if (distance <= 0.0001f)
            {
                return false;
            }

            int count = Physics.RaycastNonAlloc(
                from, delta / distance, Hits, distance, _obstacleMask, QueryTriggerInteraction.Ignore);

            for (int i = 0; i < count; i++)
            {
                if (IsObstacle(Hits[i].collider, target))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsObstacle(Collider hit, Transform target)
        {
            return hit != null
                && !hit.transform.IsChildOf(target)
                && hit.GetComponentInParent<CharacterController>() == null
                && hit.GetComponentInParent<EnemyAgent>() == null;
        }

        private void OnEnable()
        {
            if (!ActiveInstances.Contains(this))
            {
                ActiveInstances.Add(this);
            }
        }

        private void OnDisable()
        {
            ActiveInstances.Remove(this);
        }
    }
}
