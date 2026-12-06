using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 본부 단말기의 스프링클러/전등 탭 지도에, 씬에 있는 스프링클러(<see cref="SprinklerZone"/>)·전등(<see cref="ControllableLight"/>)마다
/// <b>점 버튼</b>과 <b>작동 구역 표시</b>(반투명 사각형)를 자동으로 만든다. 방을 늘릴 때 지도 UI 를 손으로 배치하지 않아도 된다.
/// <para>
/// 위치는 지도 카메라(<c>MainbaseMapCamera</c>)로 월드 좌표를 변환해 정한다 — 점은 방 안의 대표 지점, 구역 표시는 벽으로 잘라 낸 방 모양
/// (<see cref="RoomShape"/>, 없으면 방 박스 사각형).
/// 버튼 동작(해킹·1회 사용·회색 처리·미해금 숨김·중복 클릭 방지)은 기존 <see cref="SprinklerControlButtonUI"/>/<see cref="LightControlButtonUI"/> 가 그대로 맡는다.
/// 이미 씬에 손으로 만든 버튼이 연결된 장치는 건너뛴다(중복 방지).
/// </para>
/// <para>
/// <see cref="MainbaseControlUI"/> 가 Awake 에서 스프링클러·전등 탭 레이어에 붙인다. 지도 크기가 바뀌면(해상도 변경) 위치를 다시 계산한다.
/// </para>
/// </summary>
public sealed class TerminalRoomDeviceLayer : MonoBehaviour
{
    public enum Kind
    {
        Sprinkler,
        Light
    }

    // 모양·색. 바꾸려면 여기만 고친다.
    private const float DotSize = 20f;
    private const int MaxMaskSize = 256;   // 방 모양 그림의 최대 해상도
    private static readonly Color SprinklerAreaColor = new Color(0.62f, 0.42f, 1f, 0.38f);   // 작동 중 보라 반투명
    private static readonly Color LightAreaColor = new Color(0.08f, 0.08f, 0.1f, 0.6f);      // 소등 중 어두운 회색

    private Kind _kind;
    private Camera _mapCamera;
    private RectTransform _mapRect;

    private RectTransform _areaRoot;
    private RectTransform _buttonRoot;
    private Vector2 _builtForSize;
    private int _builtCount = -1;

    private readonly List<Entry> _entries = new List<Entry>(16);
    private static Sprite _dotSprite;

    private struct Entry
    {
        public RectTransform Dot;
        public RectTransform Area;
        public Bounds Room;
        public RoomShape Shape;
        public Texture2D Mask;      // 방 모양 그림(지도 크기가 바뀌면 다시 만든다)
        public Vector2 MaskForSize;
    }

    /// <summary><paramref name="layer"/>(탭 페이지)에 붙인다. 이미 붙어 있으면 그것을 돌려준다.</summary>
    public static TerminalRoomDeviceLayer Attach(GameObject layer, Kind kind, Camera mapCamera, RectTransform mapRect)
    {
        if (layer == null || mapCamera == null || mapRect == null)
        {
            return null;
        }

        TerminalRoomDeviceLayer existing = layer.GetComponent<TerminalRoomDeviceLayer>();
        TerminalRoomDeviceLayer target = existing != null ? existing : layer.AddComponent<TerminalRoomDeviceLayer>();
        target._kind = kind;
        target._mapCamera = mapCamera;
        target._mapRect = mapRect;

        // AddComponent 순간의 OnEnable 은 위 값이 들어가기 전이라 비어 있었다 — 켜져 있으면 지금 만든다.
        if (target.isActiveAndEnabled)
        {
            target.Build();
        }

        return target;
    }

    private void OnEnable()
    {
        Build();
    }

    private void LateUpdate()
    {
        if (_mapRect == null)
        {
            return;
        }

        // 해상도가 바뀌어 지도 크기가 달라졌으면 위치를 다시 잡는다.
        if (_mapRect.rect.size != _builtForSize)
        {
            Reposition();
        }
    }

    // 아직 버튼이 없는 장치마다 점 버튼과 구역 표시를 만든다(처음 탭을 열 때, 그리고 장치 수가 바뀌었을 때).
    private void Build()
    {
        if (_mapCamera == null || _mapRect == null)
        {
            return;
        }

        int count = _kind == Kind.Sprinkler
            ? FindObjectsByType<SprinklerZone>(FindObjectsSortMode.None).Length
            : FindObjectsByType<ControllableLight>(FindObjectsSortMode.None).Length;

        if (count == _builtCount)
        {
            Reposition();
            return;
        }

        EnsureRoots();
        Clear();
        _builtCount = count;

        if (_kind == Kind.Sprinkler)
        {
            HashSet<SprinklerZone> handled = new HashSet<SprinklerZone>();

            foreach (SprinklerControlButtonUI manual in GetComponentsInChildren<SprinklerControlButtonUI>(true))
            {
                if (manual.TargetZone != null && !manual.transform.IsChildOf(_buttonRoot))
                {
                    handled.Add(manual.TargetZone);
                }
            }

            foreach (SprinklerZone zone in FindObjectsByType<SprinklerZone>(FindObjectsSortMode.None))
            {
                if (!handled.Contains(zone))
                {
                    WarnIfNoArea(zone, zone.Area);
                    CreateEntry(zone.name, zone.RoomBounds, zone.Shape, SprinklerAreaColor,
                        (icon, area) => icon.gameObject.AddComponent<SprinklerControlButtonUI>().Setup(zone, icon, area));
                }
            }
        }
        else
        {
            HashSet<ControllableLight> handled = new HashSet<ControllableLight>();

            foreach (LightControlButtonUI manual in GetComponentsInChildren<LightControlButtonUI>(true))
            {
                if (manual.TargetLight != null && !manual.transform.IsChildOf(_buttonRoot))
                {
                    handled.Add(manual.TargetLight);
                }
            }

            foreach (ControllableLight light in FindObjectsByType<ControllableLight>(FindObjectsSortMode.None))
            {
                if (!handled.Contains(light))
                {
                    WarnIfNoArea(light, light.Area);
                    CreateEntry(light.name, light.RoomBounds, light.Shape, LightAreaColor,
                        (icon, area) => icon.gameObject.AddComponent<LightControlButtonUI>().Setup(light, icon, area));
                }
            }
        }

        Reposition();
    }

    // 구역이 연결되지 않은 장치는 미해금 검사 없이 처음부터 쓸 수 있게 된다 — 배치 실수일 가능성이 커서 알려 준다.
    private static void WarnIfNoArea(Object device, DiscoverableArea area)
    {
        if (area == null)
        {
            Debug.LogWarning($"[TerminalRoomDeviceLayer] {device.name} 에 구역(Area)이 연결되지 않아 미해금 상태에서도 조작할 수 있습니다. " +
                             "인스펙터에서 DiscoverableArea 를 연결하세요.", device);
        }
    }

    private void EnsureRoots()
    {
        if (_areaRoot == null)
        {
            // 구역 표시는 페이지 맨 아래(가림막·버튼보다 뒤), 점 버튼은 맨 위.
            _areaRoot = NewRect("AutoRoomAreas", (RectTransform)transform);
            _areaRoot.SetAsFirstSibling();
        }

        if (_buttonRoot == null)
        {
            _buttonRoot = NewRect("AutoRoomButtons", (RectTransform)transform);
            _buttonRoot.SetAsLastSibling();
        }
    }

    private void Clear()
    {
        for (int i = 0; i < _entries.Count; i++)
        {
            if (_entries[i].Dot != null)
            {
                Destroy(_entries[i].Dot.gameObject);
            }

            if (_entries[i].Area != null)
            {
                Destroy(_entries[i].Area.gameObject);
            }

            DestroyMask(_entries[i]);
        }

        _entries.Clear();
    }

    private void CreateEntry(string deviceName, Bounds room, RoomShape shape, Color areaColor, System.Action<Image, GameObject> bind)
    {
        // 구역 표시(작동 중에만 버튼 스크립트가 켠다).
        RectTransform area = NewRect("Area_" + deviceName, _areaRoot);
        Image areaImage = area.gameObject.AddComponent<Image>();
        areaImage.color = areaColor;
        areaImage.raycastTarget = false;
        area.gameObject.SetActive(false);

        // 점 버튼. CanvasGroup 을 먼저 붙여야 버튼 스크립트가 Awake 에서 찾아 숨김/표시에 쓴다.
        RectTransform dot = NewRect("Dot_" + deviceName, _buttonRoot);
        dot.sizeDelta = new Vector2(DotSize, DotSize);
        dot.gameObject.AddComponent<CanvasGroup>();
        Image icon = dot.gameObject.AddComponent<Image>();
        icon.sprite = GetDotSprite();
        icon.raycastTarget = true;

        bind(icon, area.gameObject);

        _entries.Add(new Entry { Dot = dot, Area = area, Room = room, Shape = shape });
    }

    // 방 박스를 지도 좌표로 옮겨 점(가운데)과 구역 사각형(네 모서리를 감싸는 사각형)을 놓는다.
    private void Reposition()
    {
        if (_mapCamera == null || _mapRect == null)
        {
            return;
        }

        _builtForSize = _mapRect.rect.size;

        for (int i = 0; i < _entries.Count; i++)
        {
            Entry entry = _entries[i];
            Bounds room = entry.Room;

            if (entry.Dot != null)
            {
                entry.Dot.localPosition = ToLayerLocal(entry.Shape != null ? entry.Shape.Anchor : room.center);
            }

            if (entry.Area != null)
            {
                Vector2 a = ToLayerLocal(new Vector3(room.min.x, room.center.y, room.min.z));
                Vector2 b = ToLayerLocal(new Vector3(room.max.x, room.center.y, room.max.z));
                Vector2 c = ToLayerLocal(new Vector3(room.min.x, room.center.y, room.max.z));
                Vector2 d = ToLayerLocal(new Vector3(room.max.x, room.center.y, room.min.z));
                Vector2 min = Vector2.Min(Vector2.Min(a, b), Vector2.Min(c, d));
                Vector2 max = Vector2.Max(Vector2.Max(a, b), Vector2.Max(c, d));

                entry.Area.localPosition = (min + max) * 0.5f;
                entry.Area.sizeDelta = max - min;

                if (entry.Shape != null && entry.MaskForSize != entry.Area.sizeDelta)
                {
                    DestroyMask(entry);
                    entry.Mask = BuildMask(entry.Shape, min, max);
                    entry.MaskForSize = entry.Area.sizeDelta;

                    Image image = entry.Area.GetComponent<Image>();

                    if (image != null && entry.Mask != null)
                    {
                        image.sprite = Sprite.Create(entry.Mask, new Rect(0, 0, entry.Mask.width, entry.Mask.height), new Vector2(0.5f, 0.5f), 100f);
                    }

                    _entries[i] = entry;
                }
            }
        }
    }

    // 구역 사각형(min~max, 레이어 좌표) 안의 각 픽셀을 지도 카메라로 되돌려 월드 위치를 구하고, 방 안이면 칠한다.
    // 지도 카메라가 회전해 있어도(위에서 90° 돌린 시점 등) 맞게 나온다.
    private Texture2D BuildMask(RoomShape shape, Vector2 min, Vector2 max)
    {
        Vector2 size = max - min;

        if (size.x < 1f || size.y < 1f)
        {
            return null;
        }

        int width = Mathf.Clamp(Mathf.CeilToInt(size.x * 0.5f), 4, MaxMaskSize);
        int height = Mathf.Clamp(Mathf.CeilToInt(size.y * 0.5f), 4, MaxMaskSize);
        Texture2D texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
        {
            name = "TerminalRoomMask",
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp,
            hideFlags = HideFlags.DontSave
        };

        Color32[] pixels = new Color32[width * height];
        Color32 on = new Color32(255, 255, 255, 255);
        Color32 off = new Color32(255, 255, 255, 0);
        Rect rect = _mapRect.rect;
        float depth = _mapCamera.nearClipPlane + 1f;

        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                Vector2 local = new Vector2(min.x + (x + 0.5f) / width * size.x, min.y + (y + 0.5f) / height * size.y);
                Vector3 onMap = _mapRect.InverseTransformPoint(_buttonRoot.TransformPoint(local));
                Vector3 viewport = new Vector3((onMap.x - rect.xMin) / rect.width, (onMap.y - rect.yMin) / rect.height, depth);
                Vector3 world = _mapCamera.ViewportToWorldPoint(viewport);
                pixels[y * width + x] = shape.ContainsXZ(world) ? on : off;
            }
        }

        texture.SetPixels32(pixels);
        texture.Apply(false, false);
        return texture;
    }

    private static void DestroyMask(Entry entry)
    {
        if (entry.Mask == null)
        {
            return;
        }

        Image image = entry.Area != null ? entry.Area.GetComponent<Image>() : null;

        if (image != null && image.sprite != null && image.sprite.texture == entry.Mask)
        {
            Sprite sprite = image.sprite;
            image.sprite = null;
            Destroy(sprite);
        }

        Destroy(entry.Mask);
    }

    // 월드 좌표 → 지도 카메라 뷰포트(0~1) → 지도 이미지 위 점 → 이 레이어의 로컬 좌표.
    private Vector2 ToLayerLocal(Vector3 world)
    {
        Vector3 viewport = _mapCamera.WorldToViewportPoint(world);
        Rect rect = _mapRect.rect;
        Vector3 onMap = new Vector3(rect.xMin + viewport.x * rect.width, rect.yMin + viewport.y * rect.height, 0f);
        Vector3 local = _buttonRoot.InverseTransformPoint(_mapRect.TransformPoint(onMap));
        return new Vector2(local.x, local.y);
    }

    private static RectTransform NewRect(string objectName, RectTransform parent)
    {
        GameObject go = new GameObject(objectName, typeof(RectTransform));
        go.layer = parent.gameObject.layer;
        RectTransform rect = (RectTransform)go.transform;
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = Vector2.zero;
        rect.sizeDelta = Vector2.zero;
        return rect;
    }

    // 동그란 점(가장자리를 부드럽게, 안쪽에 옅은 테두리). 색은 버튼 스크립트가 상태에 따라 칠한다.
    private static Sprite GetDotSprite()
    {
        if (_dotSprite != null)
        {
            return _dotSprite;
        }

        const int size = 64;
        Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            name = "TerminalRoomDot",
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp,
            hideFlags = HideFlags.DontSave
        };

        Color[] pixels = new Color[size * size];
        float radius = size * 0.5f;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float distance = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(radius, radius)) / radius;
                float alpha = Mathf.Clamp01((1f - distance) * radius * 0.5f);   // 바깥 가장자리 부드럽게
                float ring = distance > 0.72f ? 1f : 0.82f;                     // 테두리를 살짝 밝게
                pixels[y * size + x] = new Color(ring, ring, ring, alpha);
            }
        }

        texture.SetPixels(pixels);
        texture.Apply(false, true);
        _dotSprite = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        _dotSprite.hideFlags = HideFlags.DontSave;
        return _dotSprite;
    }
}