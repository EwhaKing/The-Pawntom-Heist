using UnityEngine;

/// <summary>
/// 본부 단말기(CCTV) 지도를 실제 맵에 맞춘다.
/// <list type="bullet">
/// <item><b>지도 카메라</b>: 미니맵 벽(<c>MinimapWall</c> 레이어)이 전부 들어오도록 위치·크기(orthographicSize)를 계산한다.
///   카메라가 HUD 캔버스 밑에 있으면 화면 해상도에 따라 위치가 바뀌므로 씬 최상위로 꺼낸다.
///   지도 이미지(RawImage) 비율에 맞춰 찍어서 늘어나 보이지 않는다.</item>
/// <item><b>격벽 버튼</b>(<see cref="WallControlButtonUI"/>): 연결된 격벽의 실제 위치·길이·방향(가로/세로)에 맞춰 놓는다.</item>
/// <item><b>? 가림막</b>(<see cref="MapHiddenAreaUI"/>): 연결된 구역(<see cref="DiscoverableArea"/>) 오브젝트에 BoxCollider 가 있으면 그 범위에 맞춰 놓는다.
///   없으면 손으로 놓은 그대로 둔다.</item>
/// </list>
/// 지도 크기가 바뀌면(해상도 변경) 다시 맞춘다. 스프링클러·전등 점 버튼(<see cref="TerminalRoomDeviceLayer"/>)과
/// 위치 탭 마커(PlayerPositionManager)는 같은 카메라로 위치를 계산하므로 따로 할 일이 없다.
/// <para>
/// <see cref="MainbaseControlUI"/> 가 <see cref="Attach"/> 로 붙인다. 씬에 직접 붙일 필요는 없다.
/// </para>
/// </summary>
[DefaultExecutionOrder(-100)] // 점 버튼 레이어보다 먼저 카메라를 맞춘다
[DisallowMultipleComponent]
public sealed class TerminalMapView : MonoBehaviour
{
    // 바꾸려면 여기만 고친다.
    private const string MapLayerName = "MinimapWall";
    private const float EdgePadding = 0.04f;   // 지도 가장자리 여백(비율)
    private const float CameraHeight = 50f;    // 맵 꼭대기 위로 이만큼 띄운다
    private const float DefaultWallThickness = 14f;

    private Camera _camera;
    private RectTransform _mapRect;
    private GameObject _uiRoot;
    private float _yaw;
    private bool _placeWallButtons;
    private Transform _wallButtonParent;
    private readonly System.Collections.Generic.HashSet<ControllableWall> _wallsWithButton =
        new System.Collections.Generic.HashSet<ControllableWall>();
    private readonly System.Collections.Generic.HashSet<ControllableWall> _warnedNoSpan =
        new System.Collections.Generic.HashSet<ControllableWall>();

    private Bounds _mapBounds;
    private bool _hasMapBounds;
    private bool _warnedNoMap;
    private Vector2 _fittedSize;

    /// <param name="yaw">지도 회전(도). 0 = 화면 위쪽이 월드 +Z(북쪽), 90 = 화면 위쪽이 월드 +X.</param>
    /// <param name="wallButtonParent">손으로 놓은 격벽 버튼이 하나도 없을 때 새 버튼을 둘 곳(격벽 탭 레이어). 비우면 만들지 않는다.</param>
    public static TerminalMapView Attach(Camera camera, RectTransform mapRect, GameObject uiRoot, float yaw, bool placeWallButtons,
        Transform wallButtonParent = null)
    {
        if (camera == null || mapRect == null)
        {
            return null;
        }

        TerminalMapView view = mapRect.GetComponent<TerminalMapView>();

        if (view == null)
        {
            view = mapRect.gameObject.AddComponent<TerminalMapView>();
        }

        view._camera = camera;
        view._mapRect = mapRect;
        view._uiRoot = uiRoot != null ? uiRoot : mapRect.gameObject;
        view._yaw = yaw;
        view._placeWallButtons = placeWallButtons;
        view._wallButtonParent = wallButtonParent;

        // 지도가 아직 꺼져 있어도 지금 맞춘다 — 점 버튼 레이어가 먼저 만들어져도 맞춘 카메라를 쓰게.
        view.Refresh();
        return view;
    }

    /// <summary>
    /// 버튼이 없는 격벽에 버튼을 만들고 모든 격벽 버튼을 다시 놓는다. 격벽 탭을 열 때 부른다 —
    /// 네트워크 스폰 뒤에야 켜지는 격벽도 이때는 잡힌다. 이미 버튼이 있는 격벽은 건드리지 않는다.
    /// </summary>
    public void SyncWallButtons()
    {
        if (!_placeWallButtons || _camera == null || _mapRect == null || !_hasMapBounds)
        {
            return;
        }

        if (EnsureWallButtons())
        {
            PlaceWallButtons();
        }
    }

    private void OnEnable()
    {
        Refresh();
    }

    private void LateUpdate()
    {
        if (_mapRect != null && _mapRect.rect.size != _fittedSize)
        {
            Refresh();
        }
    }

    private void Refresh()
    {
        if (_camera == null || _mapRect == null)
        {
            return;
        }

        Vector2 size = _mapRect.rect.size;

        if (size.x < 1f || size.y < 1f)
        {
            return;
        }

        if (!FitCamera(size.x / size.y))
        {
            return;
        }

        _fittedSize = size;

        if (_placeWallButtons)
        {
            EnsureWallButtons();
            PlaceWallButtons();
        }

        PlaceHiddenAreas();
    }

    // ───────────── 카메라

    private bool FitCamera(float aspect)
    {
        if (!_hasMapBounds)
        {
            _hasMapBounds = TryGetMapBounds(out _mapBounds);

            if (!_hasMapBounds)
            {
                if (!_warnedNoMap)
                {
                    _warnedNoMap = true;
                    Debug.LogWarning($"[TerminalMapView] '{MapLayerName}' 레이어의 지도 오브젝트를 찾지 못해 CCTV 지도 카메라를 맞추지 않습니다.", this);
                }

                return false;
            }
        }

        Transform cameraTransform = _camera.transform;

        // HUD 캔버스 밑에 있으면 해상도에 따라 카메라가 움직인다 → 씬 최상위로 꺼낸다.
        if (cameraTransform.parent != null && cameraTransform.parent.GetComponentInParent<Canvas>(true) != null)
        {
            cameraTransform.SetParent(null, true);
        }

        Quaternion rotation = Quaternion.Euler(90f, _yaw, 0f);
        Vector3 right = rotation * Vector3.right;
        Vector3 up = rotation * Vector3.up;

        float minR = float.MaxValue, maxR = float.MinValue, minU = float.MaxValue, maxU = float.MinValue;

        for (int i = 0; i < 4; i++)
        {
            Vector3 corner = new Vector3(
                (i & 1) == 0 ? _mapBounds.min.x : _mapBounds.max.x,
                0f,
                (i & 2) == 0 ? _mapBounds.min.z : _mapBounds.max.z);

            float r = Vector3.Dot(corner, right);
            float u = Vector3.Dot(corner, up);
            minR = Mathf.Min(minR, r);
            maxR = Mathf.Max(maxR, r);
            minU = Mathf.Min(minU, u);
            maxU = Mathf.Max(maxU, u);
        }

        float halfWidth = (maxR - minR) * 0.5f;
        float halfHeight = (maxU - minU) * 0.5f;

        _camera.orthographic = true;
        _camera.aspect = aspect; // 정사각형 렌더 텍스처라도 지도 이미지 비율로 찍어 늘어나 보이지 않게
        _camera.orthographicSize = Mathf.Max(halfHeight, halfWidth / aspect) * (1f + EdgePadding * 2f);
        _camera.nearClipPlane = 0.3f;
        _camera.farClipPlane = Mathf.Max(_camera.farClipPlane, CameraHeight + _mapBounds.size.y + 20f);

        Vector3 center = _mapBounds.center;
        cameraTransform.SetPositionAndRotation(new Vector3(center.x, _mapBounds.max.y + CameraHeight, center.z), rotation);
        return true;
    }

    private static bool TryGetMapBounds(out Bounds bounds)
    {
        bounds = new Bounds();
        int layer = LayerMask.NameToLayer(MapLayerName);

        if (layer < 0)
        {
            return false;
        }

        bool found = false;
        Renderer[] renderers = FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);

        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer renderer = renderers[i];

            if (!renderer.enabled || renderer.gameObject.layer != layer)
            {
                continue;
            }

            if (!found)
            {
                bounds = renderer.bounds;
                found = true;
            }
            else
            {
                bounds.Encapsulate(renderer.bounds);
            }
        }

        return found;
    }

    // 월드 좌표 → parent 의 로컬 UI 좌표.
    private Vector3 ToLocal(Vector3 world, Transform parent)
    {
        Vector3 viewport = _camera.WorldToViewportPoint(world);
        Rect rect = _mapRect.rect;
        Vector3 onMap = new Vector3(rect.xMin + viewport.x * rect.width, rect.yMin + viewport.y * rect.height, 0f);
        Vector3 local = parent.InverseTransformPoint(_mapRect.TransformPoint(onMap));
        local.z = 0f;
        return local;
    }

    // ───────────── 격벽 버튼

    /// <summary>
    /// 씬에 있는 격벽 중 연결된 버튼이 없는 것마다 버튼을 만든다. 손으로 놓은 버튼 하나를 본으로 삼아
    /// 같은 부모·크기·설정으로 만들고, 위치는 <see cref="PlaceWallButtons"/> 가 격벽에 맞춘다.
    /// 지도에 놓을 수 없는 격벽(문짝 BoxCollider 없음)은 건너뛴다. 새로 만든 버튼이 있으면 true.
    /// </summary>
    private bool EnsureWallButtons()
    {
        WallControlButtonUI[] buttons = _uiRoot.GetComponentsInChildren<WallControlButtonUI>(true);
        WallControlButtonUI template = null;
        _wallsWithButton.Clear();

        for (int i = 0; i < buttons.Length; i++)
        {
            WallControlButtonUI button = buttons[i];

            if (button.TargetWall != null)
            {
                _wallsWithButton.Add(button.TargetWall);
            }

            if (template == null && button.transform.parent != null)
            {
                template = button;
            }
        }

        Transform parent = template != null ? template.transform.parent : _wallButtonParent;

        if (parent == null)
        {
            return false;
        }

        // 꺼진 격벽은 조작할 수 없으므로 뺀다. 스폰 뒤에 켜지는 격벽은 격벽 탭을 열 때(SyncWallButtons) 다시 본다.
        ControllableWall[] walls = FindObjectsByType<ControllableWall>(FindObjectsInactive.Exclude, FindObjectsSortMode.InstanceID);
        bool created = false;

        for (int i = 0; i < walls.Length; i++)
        {
            ControllableWall wall = walls[i];

            if (_wallsWithButton.Contains(wall))
            {
                continue;
            }

            if (!TryGetDoorSpan(wall, out _, out _))
            {
                if (_warnedNoSpan.Add(wall))
                {
                    Debug.LogWarning($"[TerminalMapView] 격벽 '{wall.name}' 에 문짝 BoxCollider 가 없어 단말기 지도에 버튼을 만들지 않습니다.", wall);
                }

                continue;
            }

            CreateWallButton(wall, template, parent);
            _wallsWithButton.Add(wall);
            created = true;
        }

        return created;
    }

    private static void CreateWallButton(ControllableWall wall, WallControlButtonUI template, Transform parent)
    {
        GameObject go = new GameObject("WallButton_Auto_" + wall.name, typeof(RectTransform));
        go.SetActive(false); // 설정을 다 넣은 뒤 켜야 Awake 가 그 설정(둥근 모양·자물쇠)으로 돈다
        go.layer = parent.gameObject.layer;

        RectTransform rect = (RectTransform)go.transform;
        rect.SetParent(parent, false);
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);

        if (template != null)
        {
            RectTransform templateRect = (RectTransform)template.transform;
            go.layer = template.gameObject.layer;
            rect.localScale = templateRect.localScale;
            rect.sizeDelta = templateRect.rect.size; // 두께(짧은 변)를 본과 맞춘다
            rect.SetSiblingIndex(templateRect.GetSiblingIndex()); // 다른 지도 요소와의 앞뒤 순서를 본과 같게
        }
        else
        {
            rect.sizeDelta = new Vector2(DefaultWallThickness * 3f, DefaultWallThickness);
        }

        UnityEngine.UI.Image image = go.AddComponent<UnityEngine.UI.Image>();
        image.raycastTarget = true;

        WallControlButtonUI button = go.AddComponent<WallControlButtonUI>();
        button.CopySettingsFrom(template);
        button.Bind(wall);

        go.SetActive(true);
    }

    private void PlaceWallButtons()
    {
        WallControlButtonUI[] buttons = _uiRoot.GetComponentsInChildren<WallControlButtonUI>(true);

        for (int i = 0; i < buttons.Length; i++)
        {
            WallControlButtonUI button = buttons[i];
            RectTransform rect = button.transform as RectTransform;
            Transform parent = rect != null ? rect.parent : null;

            if (rect == null || parent == null || button.TargetWall == null)
            {
                continue;
            }

            if (!TryGetDoorSpan(button.TargetWall, out Vector3 endA, out Vector3 endB))
            {
                continue;
            }

            Vector3 a = ToLocal(endA, parent);
            Vector3 b = ToLocal(endB, parent);
            Vector2 delta = b - a;

            // 두께는 원래 버튼의 짧은 변을 그대로 쓴다.
            float thickness = Mathf.Min(Mathf.Abs(rect.rect.width), Mathf.Abs(rect.rect.height));

            if (thickness < 2f)
            {
                thickness = DefaultWallThickness;
            }

            float length = Mathf.Max(delta.magnitude, thickness * 1.5f);
            bool vertical = Mathf.Abs(delta.y) > Mathf.Abs(delta.x);

            rect.localRotation = Quaternion.identity;
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = vertical ? new Vector2(thickness, length) : new Vector2(length, thickness);
            rect.localPosition = (a + b) * 0.5f;
        }
    }

    // 문짝 콜라이더(꺼져 있어도)에서 가로 길이 방향의 양 끝점을 구한다.
    private static bool TryGetDoorSpan(ControllableWall wall, out Vector3 endA, out Vector3 endB)
    {
        BoxCollider[] boxes = wall.GetComponentsInChildren<BoxCollider>(true);
        float best = 0f;
        endA = endB = wall.transform.position;

        for (int i = 0; i < boxes.Length; i++)
        {
            BoxCollider box = boxes[i];

            if (box.isTrigger)
            {
                continue;
            }

            Transform t = box.transform;
            Vector3 center = t.TransformPoint(box.center);
            Vector3 ax = t.TransformVector(new Vector3(box.size.x, 0f, 0f));
            Vector3 az = t.TransformVector(new Vector3(0f, 0f, box.size.z));
            float lengthX = new Vector2(ax.x, ax.z).magnitude;
            float lengthZ = new Vector2(az.x, az.z).magnitude;
            Vector3 along = lengthX >= lengthZ ? ax : az;
            float length = Mathf.Max(lengthX, lengthZ);

            if (length > best)
            {
                best = length;
                along.y = 0f;
                endA = center - along * 0.5f;
                endB = center + along * 0.5f;
            }
        }

        return best > 0f;
    }

    // ───────────── ? 가림막

    private void PlaceHiddenAreas()
    {
        MapHiddenAreaUI[] masks = _uiRoot.GetComponentsInChildren<MapHiddenAreaUI>(true);

        for (int i = 0; i < masks.Length; i++)
        {
            MapHiddenAreaUI mask = masks[i];
            RectTransform rect = mask.transform as RectTransform;
            BoxCollider areaBox = mask.TargetArea != null ? mask.TargetArea.GetComponent<BoxCollider>() : null;

            if (rect == null || rect.parent == null || areaBox == null)
            {
                continue; // 범위 박스가 없으면 손으로 놓은 그대로 둔다
            }

            areaBox.isTrigger = true; // 지도용 범위일 뿐 — 플레이어를 막지 않게

            Bounds world = RoomShape.WorldBounds(areaBox);
            Vector2 min = new Vector2(float.MaxValue, float.MaxValue);
            Vector2 max = new Vector2(float.MinValue, float.MinValue);

            for (int c = 0; c < 4; c++)
            {
                Vector3 corner = new Vector3(
                    (c & 1) == 0 ? world.min.x : world.max.x,
                    world.min.y,
                    (c & 2) == 0 ? world.min.z : world.max.z);

                Vector2 local = ToLocal(corner, rect.parent);
                min = Vector2.Min(min, local);
                max = Vector2.Max(max, local);
            }

            rect.localRotation = Quaternion.identity;
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = max - min;
            rect.localPosition = (min + max) * 0.5f;
        }
    }
}