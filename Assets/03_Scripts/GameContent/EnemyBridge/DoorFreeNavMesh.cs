using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

namespace Pawntom.EnemyBridge
{
    /// <summary>
    /// 씬의 내비 표면을 문이 닿지 않는 아래쪽에 한 벌 더 얹는다. 문을 다루는 적이 "문을 포함한 최단 경로"를 찾는 데 쓴다.
    /// <para>
    /// 닫힌 문은 제자리의 표면만 잘라 내므로 아래쪽 표면은 언제나 문이 모두 열린 모양이다.
    /// 아무도 그 위를 걷지 않는다 — 길만 찾는다. 다른 적의 길 찾기는 표본 거리가 몇 m 라 여기까지 닿지 않는다.
    /// </para>
    /// </summary>
    public static class DoorFreeNavMesh
    {
        public static readonly Vector3 Offset = new Vector3(0f, -200f, 0f);

        private static NavMeshDataInstance _instance;
        private static NavMeshData _source;

        /// <summary>아직 없으면 얹는다. 씬에 구워 둔 내비 표면이 없으면 false.</summary>
        public static bool Ensure()
        {
            NavMeshSurface surface = Object.FindFirstObjectByType<NavMeshSurface>();

            if (surface == null || surface.navMeshData == null)
            {
                return false;
            }

            if (_instance.valid && _source == surface.navMeshData)
            {
                return true;
            }

            Remove();
            _source = surface.navMeshData;
            _instance = NavMesh.AddNavMeshData(_source, surface.transform.position + Offset, surface.transform.rotation);
            SceneManager.sceneUnloaded += HandleSceneUnloaded;
            return _instance.valid;
        }

        private static void HandleSceneUnloaded(Scene scene)
        {
            Remove();
        }

        private static void Remove()
        {
            SceneManager.sceneUnloaded -= HandleSceneUnloaded;

            if (_instance.valid)
            {
                _instance.Remove();
            }

            _instance = default(NavMeshDataInstance);
            _source = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Remove();
        }
    }
}
