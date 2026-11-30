using System.Collections.Generic;
using Fusion;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// 실제 맵(Map_Scene 1층)에서 파쿠르를 시험하는 씬을 만든다. 메뉴: Tools/Pawntom Heist/Create Parkour Map Scene.
/// <para>
/// Map_Scene 을 복사한 뒤 게임 매니저·네트워크 오브젝트·HUD 를 걷어 내고 벽·바닥 같은 지형만 남긴다.
/// 기지 남쪽 홀(서쪽 벽 x = -10.7, 폭 약 10m)에 코스 세 개를 놓는다. 빨간 바닥에 떨어지면 해당 코스 시작 발판으로 돌아온다.
/// </para>
/// <list type="number">
/// <item>A 옆벽 달리기: 맵 벽을 옆에 두고 달려 뛰어 4m 틈을 건넌다.</item>
/// <item>B 벽↔벽 이어 타기: 좁은 골목 양쪽 벽을 번갈아 타며 6m 틈을 건넌다(남쪽을 보고 달리므로 서쪽 벽이 오른쪽).</item>
/// <item>C 정면 벽 오르기 + 철봉: 2.2m 블록을 올라 철봉 네 개를 건넌다.</item>
/// </list>
/// 플레이어는 EnemyTestBootstrap(Single 모드 러너)으로 스폰한다 — 바로 Play 하면 된다.
/// </summary>
public static class ParkourMapSceneBuilder
{
    private const string SourceScenePath = "Assets/01_Scenes/Map_Scene.unity";
    private const string ScenePath = "Assets/01_Scenes/Parkour_Map_Scene.unity";

    // 게임 진행용이라 파쿠르 시험에는 필요 없는(그리고 네트워크 매니저 없이 돌면 에러를 내는) 루트.
    private static readonly string[] RemovedRoots =
    {
        "SpawnManager", "SpawnObject", "ItemDatabase", "RuleManager", "HackingManager", "AreaManager",
        "DiscoveryZones", "OldMap", "Canvas_HUD", "MinimapObjects", "StageState", "Scene Target Provider",
    };

    // 코스를 놓는 홀. 서쪽 벽(Wall1, x = -10.7, 두께 0.5)의 동쪽 면 기준.
    private const float HallWestFace = -10.45f;
    private const float PlatformHeight = 1f;

    [MenuItem("Tools/Pawntom Heist/Create Parkour Map Scene")]
    private static void Create()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
        {
            return;
        }

        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null &&
            !EditorUtility.DisplayDialog("Parkour Map Scene", $"{ScenePath} 이(가) 이미 있습니다. 새로 만들어 덮어쓸까요?", "덮어쓰기", "취소"))
        {
            return;
        }

        Build();
    }

    /// <summary>확인 창 없이 씬을 새로 만들어 저장한다(자동화용). 열려 있는 씬의 저장 안 된 변경은 버려진다.</summary>
    public static void Build()
    {
        AssetDatabase.DeleteAsset(ScenePath);

        if (!AssetDatabase.CopyAsset(SourceScenePath, ScenePath))
        {
            Debug.LogError($"[ParkourMapSceneBuilder] {SourceScenePath} 를 복사하지 못했습니다.");
            return;
        }

        Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        StripGameplay(scene);

        Material platform = ParkourTutorialSceneBuilder.NewMaterial("Platform", new Color(0.45f, 0.55f, 0.70f));
        Material lava = ParkourTutorialSceneBuilder.NewMaterial("FallFloor", new Color(0.85f, 0.15f, 0.12f));
        Material wall = ParkourTutorialSceneBuilder.NewMaterial("RunWall", new Color(0.80f, 0.68f, 0.48f));
        Material bar = ParkourTutorialSceneBuilder.NewMaterial("Bar", new Color(1.00f, 0.55f, 0.10f));

        Transform course = new GameObject("ParkourCourse").transform;
        BuildSingleWallRun(course, platform, lava);
        BuildWallToWall(course, platform, lava, wall);
        BuildClimbAndBars(course, platform, lava, bar);

        ParkourTutorialSceneBuilder.CreateHud();

        Transform spawn = new GameObject("PlayerSpawnPoint").transform;
        spawn.position = new Vector3(-5f, 0.1f, 29f);
        spawn.rotation = Quaternion.LookRotation(Vector3.back);
        ParkourTutorialSceneBuilder.CreateBootstrap(spawn);

        EditorSceneManager.SaveScene(scene, ScenePath);
        Debug.Log($"[ParkourMapSceneBuilder] {ScenePath} 생성 완료. Play 를 누르면 플레이어가 스폰됩니다.");
    }

    private static void StripGameplay(Scene scene)
    {
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            if (System.Array.IndexOf(RemovedRoots, root.name) >= 0)
            {
                Object.DestroyImmediate(root);
            }
        }

        // 남은 지형 안의 네트워크 오브젝트(금고·알람·탈출 버튼)는 게임 매니저 없이는 동작하지 않는다.
        foreach (NetworkObject networkObject in Object.FindObjectsByType<NetworkObject>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (networkObject != null && networkObject.gameObject.scene == scene)
            {
                Object.DestroyImmediate(networkObject.gameObject);
            }
        }

        // 게임 규칙 스크립트(기지·스테이지 배치 등)도 뗀다. 벽·바닥 콜라이더와 렌더러, 엔진 컴포넌트만 남는다.
        var scripts = new List<MonoBehaviour>();

        foreach (GameObject root in scene.GetRootGameObjects())
        {
            foreach (MonoBehaviour behaviour in root.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (behaviour != null && !IsEngineType(behaviour))
                {
                    scripts.Add(behaviour);
                }
            }
        }

        foreach (MonoBehaviour behaviour in scripts)
        {
            Object.DestroyImmediate(behaviour);
        }
    }

    private static bool IsEngineType(MonoBehaviour behaviour)
    {
        string ns = behaviour.GetType().Namespace;
        return ns != null && (ns.StartsWith("UnityEngine") || ns.StartsWith("Unity."));
    }

    // A: 서쪽 맵 벽을 오른쪽에 두고 남쪽(-z)으로 달려 뛰면 벽을 타고 4m 틈을 건넌다.
    private static void BuildSingleWallRun(Transform course, Material platform, Material lava)
    {
        Transform group = Child(course, "A_SingleWallRun");
        const float width = 3f;
        float x = HallWestFace + width * 0.5f;
        // 맵 벽(Wall1)은 z = -13 ~ 20.8 까지만 있다(그 북쪽은 트여 있음). 틈과 도움닫기를 벽 구간 안에 둔다.
        const float startZ0 = 14f, startZ1 = 20f; // 시작 발판(도움닫기 6m)
        const float endZ0 = 6f, endZ1 = 10f;

        Platform(group, "StartPlatform", x, width, startZ0, startZ1, platform);
        Platform(group, "EndPlatform", x, width, endZ0, endZ1, platform);
        // 다시 시작할 때 벽 쪽에 붙여 세운다(옆벽은 몸 가까이 있어야 탄다).
        Transform retry = RetryPoint(group, new Vector3(HallWestFace + 0.8f, PlatformHeight + 0.1f, startZ1 - 0.6f));
        FallFloor(group, x, width, endZ1, startZ0, lava, retry);

        Label(group, new Vector3(x, PlatformHeight + 2.4f, startZ1 - 1f),
            "A. 옆벽 달리기\nShift 달리기 → 벽 옆에서 점프\nW 유지 · Space 벽 차기");
    }

    // B: 폭 1.6m 골목. 서쪽 벽(달리는 방향 오른쪽) → 동쪽 벽(왼쪽)을 번갈아 타며 6m 틈을 건넌다.
    private static void BuildWallToWall(Transform course, Material platform, Material lava, Material wallMaterial)
    {
        Transform group = Child(course, "B_WallToWall");
        const float westFace = -3.3f, eastFace = -1.7f;
        const float width = eastFace - westFace;
        float x = (westFace + eastFace) * 0.5f;
        const float wallThickness = 0.4f, wallHeight = 3.5f;
        const float startZ0 = 9.5f, startZ1 = 14.5f;
        const float endZ0 = -1f, endZ1 = 3.5f;

        Platform(group, "StartPlatform", x, width, startZ0, startZ1, platform);
        Platform(group, "EndPlatform", x, width, endZ0, endZ1, platform);
        Transform retry = RetryPoint(group, new Vector3(x, PlatformHeight + 0.1f, startZ1 - 0.6f));
        FallFloor(group, x, width, endZ1, startZ0, lava, retry);

        // 서쪽 벽은 틈 앞쪽, 동쪽 벽은 틈 뒤쪽 — 엇갈려 있어 번갈아 타야 한다. 벽 차기 뒤 바로 닿게 3m 겹친다.
        WallSegment(group, "WestWall", westFace - wallThickness * 0.5f, wallThickness, 4.5f, startZ0 + 0.5f, wallHeight, wallMaterial);
        WallSegment(group, "EastWall", eastFace + wallThickness * 0.5f, wallThickness, endZ1 - 0.5f, 7.5f, wallHeight, wallMaterial);

        Label(group, new Vector3(x, PlatformHeight + 2.6f, startZ1 - 1f),
            "B. 벽↔벽 이어 타기\n오른쪽 벽 → Space → 왼쪽 벽");
    }

    // C: 2.2m 블록(정면 벽 오르기·올라서기) → 빨간 바닥 위 철봉 네 개 → 착지 발판.
    private static void BuildClimbAndBars(Transform course, Material platform, Material lava, Material barMaterial)
    {
        Transform group = Child(course, "C_ClimbAndBars");
        const float x0 = -6.8f, x1 = -4f;
        float x = (x0 + x1) * 0.5f;
        float width = x1 - x0;
        const float top = 2.2f;
        const float blockZ0 = 23.5f, blockZ1 = 26f;
        const float landZ0 = 16f, landZ1 = 18.5f;

        Box(group, "ClimbBlock", new Vector3(x, top * 0.5f, (blockZ0 + blockZ1) * 0.5f), new Vector3(width, top, blockZ1 - blockZ0), platform);
        Box(group, "LandingBlock", new Vector3(x, top * 0.5f, (landZ0 + landZ1) * 0.5f), new Vector3(width, top, landZ1 - landZ0), platform);

        Transform retry = RetryPoint(group, new Vector3(x, top + 0.1f, blockZ0 + 0.6f));
        retry.rotation = Quaternion.LookRotation(Vector3.back);
        FallFloor(group, x, width, landZ1, blockZ0, lava, retry);

        // 튜토리얼 씬과 같은 배치: 블록 윗면 + 2.35m, 첫 철봉은 블록 끝에서 0.4m, 1.3m 간격(철봉 도약이 닿는 거리).
        float barY = top + 2.35f;
        float[] barZ = { 23.1f, 21.8f, 20.5f, 19.2f };

        for (int i = 0; i < barZ.Length; i++)
        {
            ParkourTutorialSceneBuilder.HangingBar($"Bar{i + 1}", group, new Vector3(x, barY, barZ[i]), width - 0.4f, barMaterial);
        }

        Label(group, new Vector3(x, top + 0.2f, blockZ1 + 0.3f),
            "C. 벽 오르기 + 철봉\n블록에 붙어 W → 위에서 점프해 철봉");
    }

    // ───────────────────────── 도우미 ─────────────────────────

    private static Transform Child(Transform parent, string name)
    {
        Transform child = new GameObject(name).transform;
        child.SetParent(parent, false);
        return child;
    }

    private static void Box(Transform parent, string name, Vector3 center, Vector3 size, Material material)
    {
        ParkourTutorialSceneBuilder.Box(name, parent, center, size, material);
    }

    private static void Platform(Transform parent, string name, float x, float width, float z0, float z1, Material material)
    {
        Box(parent, name, new Vector3(x, PlatformHeight * 0.5f, (z0 + z1) * 0.5f), new Vector3(width, PlatformHeight, z1 - z0), material);
    }

    private static void WallSegment(Transform parent, string name, float x, float thickness, float z0, float z1, float height, Material material)
    {
        Box(parent, name, new Vector3(x, height * 0.5f, (z0 + z1) * 0.5f), new Vector3(thickness, height, z1 - z0), material);
    }

    /// <summary>코스는 남쪽(-z)으로 진행한다. TextMesh 는 +z 쪽에서 읽히므로 북쪽에서 다가오는 플레이어 쪽으로 돌린다.</summary>
    private static void Label(Transform parent, Vector3 position, string text)
    {
        ParkourTutorialSceneBuilder.Label(parent, position, text);
        parent.GetChild(parent.childCount - 1).rotation = Quaternion.Euler(0f, 180f, 0f);
    }

    private static Transform RetryPoint(Transform parent, Vector3 position)
    {
        Transform point = new GameObject("RetryPoint").transform;
        point.SetParent(parent, false);
        point.position = position;
        point.rotation = Quaternion.LookRotation(Vector3.back);
        return point;
    }

    /// <summary>틈 아래 빨간 바닥(보기용, 콜라이더 없음) + 떨어지면 시작 발판으로 돌려보내는 트리거.</summary>
    private static void FallFloor(Transform parent, float x, float width, float z0, float z1, Material material, Transform retry)
    {
        GameObject floor = ParkourTutorialSceneBuilder.Box("FallFloor", parent,
            new Vector3(x, 0.01f, (z0 + z1) * 0.5f), new Vector3(width, 0.02f, z1 - z0), material);
        Object.DestroyImmediate(floor.GetComponent<Collider>());

        GameObject zone = new GameObject("FallZone");
        zone.transform.SetParent(parent, false);
        zone.transform.position = new Vector3(x, 0.5f, (z0 + z1) * 0.5f);

        BoxCollider trigger = zone.AddComponent<BoxCollider>();
        trigger.isTrigger = true;
        trigger.size = new Vector3(width, 1f, z1 - z0);

        ParkourFallZone fallZone = zone.AddComponent<ParkourFallZone>();
        SerializedObject so = new SerializedObject(fallZone);
        so.FindProperty("respawnPoint").objectReferenceValue = retry;
        so.ApplyModifiedPropertiesWithoutUndo();
    }
}
