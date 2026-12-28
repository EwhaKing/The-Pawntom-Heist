using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Pawntom.Stage.Tests
{
    /// <summary>
    /// 필드 아이템은 아이템마다 ItemData.modelPrefab 으로 스폰된다(ItemSpawnManager). 그 프리팹이 네트워크로 스폰할 수 있는
    /// 월드 아이템(NetworkObject + NetworkItem)이어야 외형이 아이템별로 보인다. 타입은 Assembly-CSharp 소속이라 이름으로 본다.
    /// </summary>
    public sealed class ItemWorldPrefabTests
    {
        private const string ItemDataFolder = "Assets/07_ScriptableObject/ItemData";

        // 1층 레벨 데이터가 쓰는 아이템: 캣닢 1, 전리품 2~6, 금고 열쇠 10.
        private static readonly int[] StageItemIds = { 1, 2, 3, 4, 5, 6, 10 };

        private static Dictionary<int, GameObject> LoadItemPrefabs()
        {
            var prefabs = new Dictionary<int, GameObject>();

            foreach (string guid in AssetDatabase.FindAssets("t:ScriptableObject", new[] { ItemDataFolder }))
            {
                ScriptableObject asset = AssetDatabase.LoadAssetAtPath<ScriptableObject>(AssetDatabase.GUIDToAssetPath(guid));
                if (asset == null) continue;

                var serialized = new SerializedObject(asset);
                SerializedProperty id = serialized.FindProperty("itemId");
                SerializedProperty model = serialized.FindProperty("modelPrefab");
                if (id == null || model == null) continue;

                Assert.IsFalse(prefabs.ContainsKey(id.intValue), $"itemId {id.intValue} 가 두 ItemData 에 있다");
                prefabs[id.intValue] = model.objectReferenceValue as GameObject;
            }

            return prefabs;
        }

        private static bool HasComponentNamed(GameObject prefab, string typeName)
        {
            foreach (Component component in prefab.GetComponents<Component>())
            {
                if (component != null && component.GetType().Name == typeName) return true;
            }

            return false;
        }

        [Test]
        public void StageItems_HaveSpawnableWorldPrefab()
        {
            Dictionary<int, GameObject> prefabs = LoadItemPrefabs();

            foreach (int itemId in StageItemIds)
            {
                Assert.IsTrue(prefabs.TryGetValue(itemId, out GameObject prefab), $"itemId {itemId} 의 ItemData 가 없다");
                Assert.IsNotNull(prefab, $"itemId {itemId} 의 modelPrefab 이 비어 있다");
                Assert.IsTrue(HasComponentNamed(prefab, "NetworkObject"), $"{prefab.name}: 루트에 NetworkObject 가 없다");
                Assert.IsTrue(HasComponentNamed(prefab, "NetworkItem"), $"{prefab.name}: 루트에 NetworkItem 이 없다");
            }
        }

        [Test]
        public void StageItems_HaveDistinctWorldPrefabs()
        {
            Dictionary<int, GameObject> prefabs = LoadItemPrefabs();
            var seen = new Dictionary<GameObject, int>();

            foreach (int itemId in StageItemIds)
            {
                if (!prefabs.TryGetValue(itemId, out GameObject prefab) || prefab == null) continue;
                Assert.IsFalse(seen.TryGetValue(prefab, out int other),
                    $"itemId {itemId} 와 {other} 가 같은 프리팹({prefab.name})을 쓴다 — 필드에서 같은 모양으로 보인다");
                seen[prefab] = itemId;
            }
        }
    }
}
