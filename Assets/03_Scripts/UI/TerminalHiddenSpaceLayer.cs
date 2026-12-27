using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 본부 지도 탭 하나에, 씬의 <see cref="MapHiddenSpace"/> 들로 가림막을 자동으로 그린다.
/// <list type="bullet">
/// <item>아직 발견되지 않은 공간들을 <b>그림 한 장</b>에 한꺼번에 칠한다 — 공간이 겹쳐도 겹친 곳이 더 진해지지 않고 같은 검정 한 면으로 보인다.</item>
/// <item>공간과 공간 사이, 가림막 바깥 둘레에만 얇은 테두리를 그린다. ? 는 공간마다 하나, 그 공간 안에 들어가는 가장 큰 정사각형 안에만 넣는다.</item>
/// <item>구역이 발견되면 그 공간을 빼고 다시 칠한다.</item>
/// <item>위치는 지도 카메라로 계산한다(<see cref="TerminalMapView"/> 가 맞춘 카메라). 지도 크기나 공간 수가 바뀌면 다시 만든다.</item>
/// <item>탭의 맨 아래(첫 자식)에 깔아서 팀원 마커·버튼은 위에 보인다. 가려진 곳의 마커는 PlayerPositionManager 가 숨긴다.</item>
/// </list>
/// <see cref="MainbaseControlUI"/> 가 <see cref="Attach"/> 로 붙인다. 씬에 직접 붙일 필요는 없다.
/// </summary>
[DisallowMultipleComponent]
public sealed class TerminalHiddenSpaceLayer : MonoBehaviour
{
    // 모양을 바꾸려면 여기만 고친다.
    private static readonly Color32 FillColor = new Color32(8, 9, 10, 255);    // 검정
    private static readonly Color32 EdgeColor = new Color32(84, 84, 84, 255);    // TerminalPalette.Mid
    private const float MaskAlpha = 0.98f;      // 가림막 전체 불투명도(1 = 완전히 가림). 한 장이라 어디든 같은 농도
    private const int GapFillTexels = 3;        // 공간 사이 벽 틈(이 칸 수 이하)은 테두리 색으로 메운다
    private const int MaxTextureSize = 2048;
    private const int MarkEdgeTexels = 2;       // ? 가 테두리에 닿지 않게 비우는 칸
    private const float MarkFillRatio = 0.8f;   // ? 칸 = 공간 안에 들어가는 가장 큰 정사각형 × 이 값
    private const float MarkFontMin = 8f;
    private const float MarkFontMax = 64f;
    private const float MarkMinSide = 10f;      // 이보다 좁은 공간에는 ? 를 넣지 않는다
    private const string RootName = "AutoHiddenSpaces";

    // 공간 하나: 전체 그림 안에서 차지하는 사각형(텍셀)과 그 안의 "공간 안" 표시.
    private sealed class Entry
    {
        public MapHiddenSpace Space;
        public int X0;
        public int Y0;
        public int Width;
        public int Height;
        public bool[] Inside;
        public RectTransform Mark;
        public bool HasMark;
        public bool Hidden;
    }

    private const int Unowned = -1;
    private const int WallGap = -2;

    private static bool _warnedOverlaps;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        _warnedOverlaps = false;
    }

    private Camera _camera;
    private RectTransform _mapRect;
    private RectTransform _root;
    private RawImage _canvasImage;
    private Texture2D _texture;
    private int _texWidth;
    private int _texHeight;
    private int[] _owner;
    private Color32[] _pixels;
    private Vector2 _mapMin;
    private Vector2 _texel;
    private readonly List<Entry> _entries = new List<Entry>();
    private Vector2 _builtForSize;
    private int _builtForCount = -1;

    public static TerminalHiddenSpaceLayer Attach(GameObject layer, Camera camera, RectTransform mapRect)
    {
        if (layer == null || camera == null || mapRect == null)
        {
            return null;
        }

        TerminalHiddenSpaceLayer target = layer.GetComponent<TerminalHiddenSpaceLayer>();

        if (target == null)
        {
            target = layer.AddComponent<TerminalHiddenSpaceLayer>();
        }

        target._camera = camera;
        target._mapRect = mapRect;

        if (layer.activeInHierarchy)
        {
            target.RefreshIfNeeded();
        }

        return target;
    }

    private void OnEnable()
    {
        RefreshIfNeeded();
    }

    private void LateUpdate()
    {
        RefreshIfNeeded();
    }

    private void OnDestroy()
    {
        ClearMarks();

        if (_texture != null)
        {
            Destroy(_texture);
        }
    }

    // 지도 크기나 공간 수가 바뀌면 다시 만들고, 발견 상태가 바뀌었으면 다시 칠한다.
    private void RefreshIfNeeded()
    {
        if (_camera == null || _mapRect == null)
        {
            return;
        }

        if (_mapRect.rect.size != _builtForSize || CountShapedSpaces() != _builtForCount)
        {
            Rebuild();
        }

        bool changed = false;

        for (int i = 0; i < _entries.Count; i++)
        {
            Entry entry = _entries[i];
            bool hidden = entry.Space != null && entry.Space.isActiveAndEnabled && entry.Space.IsHidden;

            if (hidden != entry.Hidden)
            {
                entry.Hidden = hidden;
                changed = true;
            }
        }

        if (changed)
        {
            Repaint();
        }
    }

    private static int CountShapedSpaces()
    {
        int count = 0;
        IReadOnlyList<MapHiddenSpace> spaces = MapHiddenSpace.Active;

        for (int i = 0; i < spaces.Count; i++)
        {
            if (spaces[i] != null && spaces[i].Shape != null)
            {
                count++;
            }
        }

        return count;
    }

    // ───────────── 만들기

    private void Rebuild()
    {
        Vector2 size = _mapRect.rect.size;

        if (size.x < 1f || size.y < 1f)
        {
            return;
        }

        ClearMarks();
        EnsureRoot();
        _builtForSize = size;
        _builtForCount = CountShapedSpaces();

        // 그림 한 장 = 지도 이미지 전체. 대략 UI 1픽셀당 1텍셀.
        GetMapRectInRoot(out Vector2 mapMin, out Vector2 mapMax);
        Vector2 mapSize = mapMax - mapMin;
        float scale = Mathf.Min(1f, MaxTextureSize / Mathf.Max(mapSize.x, mapSize.y));
        _texWidth = Mathf.Max(4, Mathf.CeilToInt(mapSize.x * scale));
        _texHeight = Mathf.Max(4, Mathf.CeilToInt(mapSize.y * scale));
        _owner = new int[_texWidth * _texHeight];
        _pixels = new Color32[_texWidth * _texHeight];

        if (_texture == null || _texture.width != _texWidth || _texture.height != _texHeight)
        {
            if (_texture != null)
            {
                Destroy(_texture);
            }

            _texture = new Texture2D(_texWidth, _texHeight, TextureFormat.RGBA32, false)
            {
                name = "TerminalHiddenSpaces",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontSave
            };
        }

        EnsureCanvasImage(mapMin, mapMax);

        // 정사영 카메라라 텍셀 → 월드는 1차식이다. 세 점만 계산해 나머지는 더해 간다.
        Vector2 texel = new Vector2(mapSize.x / _texWidth, mapSize.y / _texHeight);
        _mapMin = mapMin;
        _texel = texel;
        Vector3 origin = ToWorld(mapMin + texel * 0.5f);
        Vector3 stepX = ToWorld(mapMin + new Vector2(texel.x * 1.5f, texel.y * 0.5f)) - origin;
        Vector3 stepY = ToWorld(mapMin + new Vector2(texel.x * 0.5f, texel.y * 1.5f)) - origin;

        IReadOnlyList<MapHiddenSpace> spaces = MapHiddenSpace.Active;
        WarnOverlaps(spaces);

        for (int i = 0; i < spaces.Count; i++)
        {
            MapHiddenSpace space = spaces[i];

            if (space == null || space.Shape == null)
            {
                continue;
            }

            Entry entry = CreateEntry(space, mapMin, texel, origin, stepX, stepY);

            if (entry != null)
            {
                _entries.Add(entry);
            }
        }

        Repaint();
    }

    private Entry CreateEntry(MapHiddenSpace space, Vector2 mapMin, Vector2 texel, Vector3 origin, Vector3 stepX, Vector3 stepY)
    {
        RoomShape shape = space.Shape;
        Bounds bounds = shape.Bounds;

        // 공간 상자의 네 모서리 → 그림 안의 텍셀 사각형.
        Vector2 min = new Vector2(float.MaxValue, float.MaxValue);
        Vector2 max = new Vector2(float.MinValue, float.MinValue);

        for (int c = 0; c < 4; c++)
        {
            Vector3 corner = new Vector3(
                (c & 1) == 0 ? bounds.min.x : bounds.max.x,
                shape.FloorY,
                (c & 2) == 0 ? bounds.min.z : bounds.max.z);

            Vector2 local = ToLocal(corner);
            min = Vector2.Min(min, local);
            max = Vector2.Max(max, local);
        }

        int x0 = Mathf.Clamp(Mathf.FloorToInt((min.x - mapMin.x) / texel.x) - 1, 0, _texWidth - 1);
        int y0 = Mathf.Clamp(Mathf.FloorToInt((min.y - mapMin.y) / texel.y) - 1, 0, _texHeight - 1);
        int x1 = Mathf.Clamp(Mathf.CeilToInt((max.x - mapMin.x) / texel.x) + 1, 0, _texWidth - 1);
        int y1 = Mathf.Clamp(Mathf.CeilToInt((max.y - mapMin.y) / texel.y) + 1, 0, _texHeight - 1);
        int width = x1 - x0 + 1;
        int height = y1 - y0 + 1;

        if (width < 2 || height < 2)
        {
            return null;
        }

        bool[] inside = new bool[width * height];

        for (int y = 0; y < height; y++)
        {
            Vector3 row = origin + stepY * (y0 + y) + stepX * x0;

            for (int x = 0; x < width; x++)
            {
                inside[y * width + x] = shape.ContainsXZ(row + stepX * x);
            }
        }

        Entry entry = new Entry
        {
            Space = space,
            X0 = x0,
            Y0 = y0,
            Width = width,
            Height = height,
            Inside = inside,
            Hidden = false
        };

        // ? 자리는 칠할 때(Repaint) 정한다 — 겹친 공간끼리 같은 자리에 ? 를 두지 않게.
        entry.Mark = CreateMark(space.name);
        entry.Mark.gameObject.SetActive(false);
        return entry;
    }

    private RectTransform CreateMark(string spaceName)
    {
        GameObject markGo = new GameObject("UnknownMark_" + spaceName, typeof(RectTransform), typeof(CanvasRenderer), typeof(TMPro.TextMeshProUGUI));
        markGo.layer = gameObject.layer;
        RectTransform mark = (RectTransform)markGo.transform;
        mark.SetParent(_root, false);
        mark.anchorMin = new Vector2(0.5f, 0.5f);
        mark.anchorMax = new Vector2(0.5f, 0.5f);
        mark.pivot = new Vector2(0.5f, 0.5f);

        TMPro.TextMeshProUGUI text = markGo.GetComponent<TMPro.TextMeshProUGUI>();
        text.text = "?";
        text.fontStyle = TMPro.FontStyles.Bold;
        text.alignment = TMPro.TextAlignmentOptions.Center;
        text.color = new Color(TerminalPalette.Light.r, TerminalPalette.Light.g, TerminalPalette.Light.b, 0.95f);
        text.raycastTarget = false;
        text.enableAutoSizing = true;           // 칸 안에 맞을 때까지 글자를 줄인다
        text.fontSizeMin = MarkFontMin;
        text.fontSizeMax = MarkFontMax;
        text.margin = Vector4.zero;
        text.overflowMode = TMPro.TextOverflowModes.Truncate;
        return mark;
    }

    // ───────────── 칠하기

    // 가려진 공간들을 한 장에 칠한다. 텍셀마다 "주인" 공간을 하나만 정해서 겹쳐도 한 번만 칠한다.
    // 공간 사이 벽 틈은 테두리 색으로 메우고, 테두리는 주인이 바뀌는 곳(공간 사이)과 바깥 둘레에만 그린다.
    // ? 는 공간마다 "자기가 주인인 칸" 안에서만 자리를 잡는다 — 겹친 공간끼리 ? 가 겹치지 않는다.
    private void Repaint()
    {
        if (_texture == null || _owner == null)
        {
            return;
        }

        int w = _texWidth;
        int h = _texHeight;

        for (int i = 0; i < _owner.Length; i++)
        {
            _owner[i] = Unowned;
        }

        for (int e = 0; e < _entries.Count; e++)
        {
            Entry entry = _entries[e];

            if (!entry.Hidden)
            {
                continue;
            }

            for (int y = 0; y < entry.Height; y++)
            {
                int row = (entry.Y0 + y) * w + entry.X0;

                for (int x = 0; x < entry.Width; x++)
                {
                    if (entry.Inside[y * entry.Width + x] && _owner[row + x] == Unowned)
                    {
                        _owner[row + x] = e;
                    }
                }
            }
        }

        FillWallGaps(w, h);

        Color32 clear = new Color32(0, 0, 0, 0);

        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                int i = y * w + x;
                int own = _owner[i];

                if (own == Unowned)
                {
                    _pixels[i] = clear;
                    continue;
                }

                if (own == WallGap)
                {
                    _pixels[i] = EdgeColor;
                    continue;
                }

                bool edge =
                    OwnerAt(x - 1, y) != own || OwnerAt(x + 1, y) != own ||
                    OwnerAt(x, y - 1) != own || OwnerAt(x, y + 1) != own ||
                    // 바깥 둘레는 한 칸 더 두껍게
                    OwnerAt(x - 2, y) == Unowned || OwnerAt(x + 2, y) == Unowned ||
                    OwnerAt(x, y - 2) == Unowned || OwnerAt(x, y + 2) == Unowned;

                _pixels[i] = edge ? EdgeColor : FillColor;
            }
        }

        _texture.SetPixels32(_pixels);
        _texture.Apply(false, false);
        PlaceMarks();
    }

    // 가로·세로로 양쪽이 가림막인 짧은 빈칸(벽 두께·모서리 틈)을 메운다. 바깥 둘레는 한쪽만 가림막이라 메우지 않는다.
    private void FillWallGaps(int w, int h)
    {
        for (int y = 0; y < h; y++)
        {
            int last = -1;

            for (int x = 0; x < w; x++)
            {
                if (_owner[y * w + x] < 0)
                {
                    continue;
                }

                if (last >= 0 && x - last > 1 && x - last - 1 <= GapFillTexels)
                {
                    for (int g = last + 1; g < x; g++)
                    {
                        _owner[y * w + g] = WallGap;
                    }
                }

                last = x;
            }
        }

        for (int x = 0; x < w; x++)
        {
            int last = -1;

            for (int y = 0; y < h; y++)
            {
                int own = _owner[y * w + x];

                if (own == Unowned)
                {
                    continue;
                }

                if (own >= 0 && last >= 0 && y - last > 1 && y - last - 1 <= GapFillTexels)
                {
                    for (int g = last + 1; g < y; g++)
                    {
                        if (_owner[g * w + x] == Unowned)
                        {
                            _owner[g * w + x] = WallGap;
                        }
                    }
                }

                if (own >= 0)
                {
                    last = y;
                }
            }
        }
    }

    private void PlaceMarks()
    {
        for (int e = 0; e < _entries.Count; e++)
        {
            Entry entry = _entries[e];

            if (entry.Mark == null)
            {
                continue;
            }

            if (!entry.Hidden)
            {
                entry.Mark.gameObject.SetActive(false);
                continue;
            }

            bool[] owned = new bool[entry.Width * entry.Height];
            bool any = false;

            for (int y = 0; y < entry.Height; y++)
            {
                int row = (entry.Y0 + y) * _texWidth + entry.X0;

                for (int x = 0; x < entry.Width; x++)
                {
                    bool mine = _owner[row + x] == e;
                    owned[y * entry.Width + x] = mine;
                    any |= mine;
                }
            }

            float side = 0f;
            int markX = 0, markY = 0;

            if (any)
            {
                FindMarkSquare(owned, entry.Width, entry.Height, out markX, out markY, out int markTexels);
                side = markTexels * Mathf.Min(_texel.x, _texel.y);
            }

            entry.HasMark = side >= MarkMinSide;
            entry.Mark.gameObject.SetActive(entry.HasMark);

            if (entry.HasMark)
            {
                float markSide = side * MarkFillRatio;
                entry.Mark.sizeDelta = new Vector2(markSide, markSide);
                entry.Mark.localPosition = _mapMin + new Vector2((entry.X0 + markX + 0.5f) * _texel.x, (entry.Y0 + markY + 0.5f) * _texel.y);
            }
        }
    }

    private int OwnerAt(int x, int y)
    {
        if (x < 0 || y < 0 || x >= _texWidth || y >= _texHeight)
        {
            return -1;
        }

        return _owner[y * _texWidth + x];
    }

    // ───────────── ? 자리

    // 체스판 거리 변환: 각 텍셀에서 공간 밖까지 몇 칸인가. 가장 먼 텍셀 = 가장 큰 정사각형의 중심.
    // 같은 거리가 여럿이면(긴 복도) 공간 무게중심에 가장 가까운 곳을 고른다.
    private static void FindMarkSquare(bool[] inside, int width, int height, out int bestX, out int bestY, out int sideTexels)
    {
        int[] dist = new int[width * height];
        double sumX = 0, sumY = 0;
        int count = 0;

        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int i = y * width + x;

                if (!inside[i])
                {
                    continue;
                }

                sumX += x;
                sumY += y;
                count++;
                dist[i] = 1 + Mathf.Min(
                    Mathf.Min(Get(dist, width, height, x - 1, y), Get(dist, width, height, x, y - 1)),
                    Mathf.Min(Get(dist, width, height, x - 1, y - 1), Get(dist, width, height, x + 1, y - 1)));
            }
        }

        int best = 0;
        float bestSqr = float.MaxValue;
        float cx = count > 0 ? (float)(sumX / count) : 0f;
        float cy = count > 0 ? (float)(sumY / count) : 0f;
        bestX = 0;
        bestY = 0;

        for (int y = height - 1; y >= 0; y--)
        {
            for (int x = width - 1; x >= 0; x--)
            {
                int i = y * width + x;

                if (!inside[i])
                {
                    continue;
                }

                int d = Mathf.Min(dist[i], 1 + Mathf.Min(
                    Mathf.Min(Get(dist, width, height, x + 1, y), Get(dist, width, height, x, y + 1)),
                    Mathf.Min(Get(dist, width, height, x + 1, y + 1), Get(dist, width, height, x - 1, y + 1))));
                dist[i] = d;

                float sqr = (x - cx) * (x - cx) + (y - cy) * (y - cy);

                if (d > best || (d == best && sqr < bestSqr))
                {
                    best = d;
                    bestSqr = sqr;
                    bestX = x;
                    bestY = y;
                }
            }
        }

        sideTexels = Mathf.Max(0, (best - MarkEdgeTexels) * 2 - 1);
    }

    private static int Get(int[] dist, int width, int height, int x, int y)
    {
        return x < 0 || y < 0 || x >= width || y >= height ? 0 : dist[y * width + x];
    }

    // ───────────── 좌표·오브젝트

    private void EnsureRoot()
    {
        if (_root != null)
        {
            return;
        }

        Transform existing = transform.Find(RootName);
        GameObject go = existing != null ? existing.gameObject : new GameObject(RootName, typeof(RectTransform));
        go.layer = gameObject.layer;

        _root = (RectTransform)go.transform;
        _root.SetParent(transform, false);
        _root.anchorMin = new Vector2(0.5f, 0.5f);
        _root.anchorMax = new Vector2(0.5f, 0.5f);
        _root.pivot = new Vector2(0.5f, 0.5f);
        _root.sizeDelta = Vector2.zero;
        _root.localPosition = Vector3.zero;
        _root.localRotation = Quaternion.identity;
        _root.localScale = Vector3.one;
        _root.SetAsFirstSibling(); // 맨 아래 — 팀원 마커·버튼이 위에 보이게
    }

    private void EnsureCanvasImage(Vector2 mapMin, Vector2 mapMax)
    {
        if (_canvasImage == null)
        {
            GameObject go = new GameObject("HiddenSpaces", typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
            go.layer = gameObject.layer;
            RectTransform rect = (RectTransform)go.transform;
            rect.SetParent(_root, false);
            _canvasImage = go.GetComponent<RawImage>();
            _canvasImage.raycastTarget = false;
            _canvasImage.color = new Color(1f, 1f, 1f, MaskAlpha);
        }

        _canvasImage.rectTransform.SetAsFirstSibling(); // ? 들보다 아래
        RectTransform imageRect = _canvasImage.rectTransform;
        imageRect.anchorMin = new Vector2(0.5f, 0.5f);
        imageRect.anchorMax = new Vector2(0.5f, 0.5f);
        imageRect.pivot = new Vector2(0.5f, 0.5f);
        imageRect.sizeDelta = mapMax - mapMin;
        imageRect.localPosition = (mapMin + mapMax) * 0.5f;
        _canvasImage.texture = _texture;
    }

    // 지도 이미지(MapRawImage) 사각형을 _root 좌표로.
    private void GetMapRectInRoot(out Vector2 min, out Vector2 max)
    {
        Rect rect = _mapRect.rect;
        min = new Vector2(float.MaxValue, float.MaxValue);
        max = new Vector2(float.MinValue, float.MinValue);

        for (int c = 0; c < 4; c++)
        {
            Vector3 corner = new Vector3((c & 1) == 0 ? rect.xMin : rect.xMax, (c & 2) == 0 ? rect.yMin : rect.yMax, 0f);
            Vector2 local = _root.InverseTransformPoint(_mapRect.TransformPoint(corner));
            min = Vector2.Min(min, local);
            max = Vector2.Max(max, local);
        }
    }

    // 월드 → _root 좌표.
    private Vector2 ToLocal(Vector3 world)
    {
        Vector3 viewport = _camera.WorldToViewportPoint(world);
        Rect rect = _mapRect.rect;
        Vector3 onMap = new Vector3(rect.xMin + viewport.x * rect.width, rect.yMin + viewport.y * rect.height, 0f);
        return _root.InverseTransformPoint(_mapRect.TransformPoint(onMap));
    }

    // _root 좌표 → 월드(위에서 내려다보는 카메라라 높이는 무시해도 된다).
    private Vector3 ToWorld(Vector2 local)
    {
        Vector3 onMap = _mapRect.InverseTransformPoint(_root.TransformPoint(local));
        Rect rect = _mapRect.rect;
        Vector3 viewport = new Vector3((onMap.x - rect.xMin) / rect.width, (onMap.y - rect.yMin) / rect.height, _camera.nearClipPlane + 1f);
        return _camera.ViewportToWorldPoint(viewport);
    }

    private void ClearMarks()
    {
        for (int i = 0; i < _entries.Count; i++)
        {
            if (_entries[i].Mark != null)
            {
                Destroy(_entries[i].Mark.gameObject);
            }
        }

        _entries.Clear();
    }

    // 두 공간 오브젝트가 같은 공간(또는 한쪽이 다른 쪽 안)을 덮으면 ? 가 겹친다. 한 번만 알려 준다.
    private static void WarnOverlaps(IReadOnlyList<MapHiddenSpace> spaces)
    {
        if (_warnedOverlaps || spaces.Count == 0)
        {
            return;
        }

        _warnedOverlaps = true;

        for (int a = 0; a < spaces.Count; a++)
        {
            for (int b = a + 1; b < spaces.Count; b++)
            {
                MapHiddenSpace first = spaces[a];
                MapHiddenSpace second = spaces[b];

                if (first == null || second == null || first.Shape == null || second.Shape == null)
                {
                    continue;
                }

                if (first.Shape.ContainsXZ(second.transform.position) || second.Shape.ContainsXZ(first.transform.position))
                {
                    Debug.LogWarning($"[TerminalHiddenSpaceLayer] '{first.name}'({PathOf(first)}) 와 '{second.name}'({PathOf(second)}) 가 같은 공간을 덮습니다. " +
                                     "둘 사이가 벽·격벽으로 막혀 있지 않거나, 같은 방에 공간 오브젝트를 두 개 둔 경우입니다.", first);
                }
            }
        }
    }

    private static string PathOf(MapHiddenSpace space)
    {
        Transform parent = space.transform.parent;
        return parent != null ? parent.name + "/" + space.name : space.name;
    }
}