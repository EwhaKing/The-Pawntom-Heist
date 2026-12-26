using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>기존 파쿠르 코스를 보존하면서 환풍구와 창틀 시험 구조물을 추가한다.</summary>
public static class ParkourPassageExamplesBuilder
{
    private const string ScenePath = "Assets/01_Scenes/Parkour_Tutorial_Scene.unity";
    private const string RootName = "PassageExamples";

    [MenuItem("Tools/Pawntom Heist/Add Passage Examples To Parkour Tutorial")]
    public static void AddExamples()
    {
        Scene scene = SceneManager.GetActiveScene();
        if (scene.path != ScenePath || EditorApplication.isPlayingOrWillChangePlaymode)
        {
            Debug.LogError("[PassageExamples] Play를 끄고 Parkour_Tutorial_Scene을 열어 주세요.");
            return;
        }
        foreach (GameObject existing in scene.GetRootGameObjects())
        {
            if (existing.name == RootName)
            {
                Selection.activeGameObject = existing;
                return;
            }
        }

        Transform root = new GameObject(RootName).transform;
        Undo.RegisterCreatedObjectUndo(root.gameObject, "Add passage examples");
        Material metal = ParkourTutorialSceneBuilder.NewMaterial("PassageMetal", new Color(0.35f, 0.55f, 0.65f));
        Material frame = ParkourTutorialSceneBuilder.NewMaterial("VaultFrame", new Color(0.65f, 0.45f, 0.25f));

        // 기존 중앙 벽 코스 옆, 시작 방의 오른쪽. 내부 폭 1.4m·높이 1.8m로 보행 통과를 시험한다.
        Transform vent = new GameObject("Vent_CalicoOnly").transform;
        vent.SetParent(root, false);
        vent.localPosition = new Vector3(4f, 0f, -11f);
        Box("Left", vent, new Vector3(-0.8f, 1f, 0f), new Vector3(0.2f, 2f, 3f), metal);
        Box("Right", vent, new Vector3(0.8f, 1f, 0f), new Vector3(0.2f, 2f, 3f), metal);
        Box("Roof", vent, new Vector3(0f, 1.9f, 0f), new Vector3(1.8f, 0.2f, 3f), metal);
        GameObject blocker = new GameObject("VentAccessBlocker");
        blocker.transform.SetParent(vent, false);
        BoxCollider collider = blocker.AddComponent<BoxCollider>();
        collider.center = new Vector3(0f, 0.9f, 0f);
        collider.size = new Vector3(1.4f, 1.8f, 0.2f);
        blocker.AddComponent<VentPassage>();
        ParkourTutorialSceneBuilder.Label(vent, new Vector3(0f, 2.2f, 0f), "VENT\nCalicoCat only\nSet Test Cat Type on bootstrap before Play");

        // 시작 방 왼쪽. 별도 애니메이션 없이 기존 점프·턱 넘기 감각을 비교하는 구조물이다.
        Transform window = new GameObject("WindowVaultPrototype").transform;
        window.SetParent(root, false);
        window.localPosition = new Vector3(-4f, 0f, -11f);
        Box("Sill_1.1m", window, new Vector3(0f, 0.55f, 0f), new Vector3(2.4f, 1.1f, 0.35f), frame);
        Box("LeftPost", window, new Vector3(-1.35f, 1.65f, 0f), new Vector3(0.3f, 3.3f, 0.35f), frame);
        Box("RightPost", window, new Vector3(1.35f, 1.65f, 0f), new Vector3(0.3f, 3.3f, 0.35f), frame);
        Box("Top", window, new Vector3(0f, 3.15f, 0f), new Vector3(3f, 0.3f, 0.35f), frame);
        ParkourTutorialSceneBuilder.Label(window, new Vector3(0f, 3.5f, 0f), "WINDOW VAULT PROTOTYPE\nJump toward sill, then W / Space to mantle\nNo slide animation yet");

        EditorSceneManager.MarkSceneDirty(scene);
        Selection.activeGameObject = root.gameObject;
        Debug.Log("[PassageExamples] 환풍구·창틀 예시를 추가했습니다. 배치를 확인한 후 씬을 저장하세요.");
    }

    private static void Box(string name, Transform parent, Vector3 position, Vector3 size, Material material)
    {
        ParkourTutorialSceneBuilder.Box(name, parent, position, size, material);
    }
}
