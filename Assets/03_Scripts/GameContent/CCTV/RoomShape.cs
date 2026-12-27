using System.Collections.Generic;
using Fusion;
using UnityEngine;

/// <summary>
/// 벽과 문으로 둘러싸인 "방 모양"을 바닥 격자로 구한다. 스프링클러(<see cref="SprinklerZone"/>)·전등(<see cref="ControllableLight"/>)이
/// 손으로 맞춘 박스 대신 이 모양으로 "방 안인가"를 판정한다. 그래서 박스가 복도까지 삐져나와도 벽 너머는 들어가지 않는다.
/// <para>
/// 동작: 장치 위치에서 시작해 바닥 높이 + <see cref="SliceHeight"/> 단면에서 벽에 막힐 때까지 칸을 채운다(flood fill).
/// <list type="bullet">
/// <item>벽 = 높이 <see cref="WallMinHeight"/> 이상이고 두께 <see cref="WallMaxThickness"/> 이하인 고정 콜라이더(Box/Mesh). 상자·가구·계단 덩어리는 벽이 아니라 방에 포함된다.</item>
/// <item>기둥·벽기둥·책장·가벽처럼 벽만큼 높아도 방 안에 서 있는 것(길이 <see cref="FurnitureMaxLength"/> 이하, 너머에 다른 공간이 없음)은 방에 포함한다.</item>
/// <item>문(<see cref="ControllableWall"/>)은 열려 있어도 항상 벽으로 친다 — 문이 열렸다고 복도까지 방이 되지 않게.</item>
/// <item>플레이어·적·아이템처럼 NetworkObject 가 붙은 것(문 제외)과 트리거는 무시한다.</item>
/// </list>
/// 문 없는 출입구(뚫린 통로)가 있으면 채우기가 새어 나간다. 그래서 채우는 범위를 <c>clip</c>(장치의 BoxCollider, 없으면 반경 <see cref="DefaultSearchRadius"/>m)으로 자른다.
/// 박스는 방보다 넉넉하게만 잡으면 되고, 실제 경계는 벽이 정한다. 박스 끝까지 새어 나가면 <see cref="Leaked"/> 가 true 다.
/// </para>
/// <para>
/// 씬의 콜라이더만 읽고 물리 질의는 하지 않는다 — Awake 에서 불러도 되고, 호스트·클라이언트가 같은 결과를 얻는다.
/// </para>
/// </summary>
public sealed class RoomShape
{
    // 바꾸려면 여기만 고친다.
    public const float CellSize = 0.5f;            // 격자 한 칸(m)
    public const float DefaultSearchRadius = 20f;  // 범위 박스가 없을 때 장치 둘레로 찾는 반경(m)
    private const float WallMinHeight = 2.5f;      // 이보다 낮으면 벽이 아니다(상자·난간)
    private const float WallMaxThickness = 1.0f;   // 이보다 두꺼우면 벽이 아니다(계단 덩어리·기둥 블록)
    private const float FurnitureMaxLength = 4.5f; // 이보다 짧으면 벽이 아니라 방 안에 선 물건(기둥·벽기둥·책장·가벽)일 수 있다
    private const float PillarMaxLength = 1.5f;    // 이보다 짧으면 기둥이다. 뒤에 갇힌 작은 틈까지 방으로 친다
    private const int PocketMaxCells = 8;          // 기둥 뒤에 갇힌 틈으로 보는 최대 칸 수
    private const float SliceHeight = 1.2f;        // 바닥에서 이 높이의 단면으로 벽을 본다
    private const float RoomHeight = 5.5f;         // 바닥 위 이 높이까지를 방 안으로 친다(천장에 단 장치 포함)
    private const int MaxCellsPerAxis = 400;
    private const int MinCells = 4;

    private readonly float _originX;
    private readonly float _originZ;
    private readonly int _nx;
    private readonly int _nz;
    private readonly bool[] _inside;

    /// <summary>방 칸들을 감싸는 상자(높이는 바닥~바닥+<see cref="RoomHeight"/>).</summary>
    public Bounds Bounds { get; }

    /// <summary>방 안의 대표 지점(무게중심에 가장 가까운 방 칸). 지도 점 버튼 위치.</summary>
    public Vector3 Anchor { get; }

    /// <summary>벽·문으로 다 막히지 않아 범위 끝까지 새어 나갔는가.</summary>
    public bool Leaked { get; }

    public int CellCount { get; }

    public float FloorY { get; }

    private RoomShape(float originX, float originZ, int nx, int nz, bool[] inside, float floorY, bool leaked)
    {
        _originX = originX;
        _originZ = originZ;
        _nx = nx;
        _nz = nz;
        _inside = inside;
        FloorY = floorY;
        Leaked = leaked;

        int minI = nx, minJ = nz, maxI = -1, maxJ = -1, count = 0;
        double sumI = 0, sumJ = 0;

        for (int j = 0; j < nz; j++)
        {
            for (int i = 0; i < nx; i++)
            {
                if (!inside[j * nx + i])
                {
                    continue;
                }

                count++;
                sumI += i;
                sumJ += j;
                minI = Mathf.Min(minI, i);
                maxI = Mathf.Max(maxI, i);
                minJ = Mathf.Min(minJ, j);
                maxJ = Mathf.Max(maxJ, j);
            }
        }

        CellCount = count;

        Vector3 min = new Vector3(originX + minI * CellSize, floorY, originZ + minJ * CellSize);
        Vector3 max = new Vector3(originX + (maxI + 1) * CellSize, floorY + RoomHeight, originZ + (maxJ + 1) * CellSize);
        Bounds bounds = new Bounds();
        bounds.SetMinMax(min, max);
        Bounds = bounds;

        // 무게중심 칸이 방 밖(ㄱ자 방 등)이면 가장 가까운 방 칸으로.
        float ci = count > 0 ? (float)(sumI / count) : 0f;
        float cj = count > 0 ? (float)(sumJ / count) : 0f;
        int bestI = 0, bestJ = 0;
        float bestSqr = float.MaxValue;

        for (int j = minJ; j <= maxJ; j++)
        {
            for (int i = minI; i <= maxI; i++)
            {
                if (!inside[j * nx + i])
                {
                    continue;
                }

                float sqr = (i - ci) * (i - ci) + (j - cj) * (j - cj);

                if (sqr < bestSqr)
                {
                    bestSqr = sqr;
                    bestI = i;
                    bestJ = j;
                }
            }
        }

        Anchor = new Vector3(originX + (bestI + 0.5f) * CellSize, floorY, originZ + (bestJ + 0.5f) * CellSize);
    }

    /// <summary>그 지점이 방 안인가(높이 포함: 바닥-0.5m ~ 바닥+<see cref="RoomHeight"/>).</summary>
    public bool Contains(Vector3 point)
    {
        if (point.y < FloorY - 0.5f || point.y > FloorY + RoomHeight)
        {
            return false;
        }

        return ContainsXZ(point);
    }

    /// <summary>그 지점이 위에서 봤을 때 방 안인가(높이는 보지 않는다).</summary>
    public bool ContainsXZ(Vector3 point)
    {
        int i = Mathf.FloorToInt((point.x - _originX) / CellSize);
        int j = Mathf.FloorToInt((point.z - _originZ) / CellSize);

        if (i < 0 || j < 0 || i >= _nx || j >= _nz)
        {
            return false;
        }

        return _inside[j * _nx + i];
    }

    /// <summary>씬 뷰에서 방 칸을 그린다(줄마다 이어 붙여 상자 수를 줄인다).</summary>
    public void DrawGizmos(Color color)
    {
        Gizmos.color = color;
        float y = FloorY + 0.05f;

        for (int j = 0; j < _nz; j++)
        {
            int start = -1;

            for (int i = 0; i <= _nx; i++)
            {
                bool on = i < _nx && _inside[j * _nx + i];

                if (on && start < 0)
                {
                    start = i;
                }
                else if (!on && start >= 0)
                {
                    float x0 = _originX + start * CellSize;
                    float x1 = _originX + i * CellSize;
                    float z = _originZ + (j + 0.5f) * CellSize;
                    Gizmos.DrawCube(new Vector3((x0 + x1) * 0.5f, y, z), new Vector3(x1 - x0, 0.05f, CellSize));
                    start = -1;
                }
            }
        }
    }

    /// <summary>
    /// BoxCollider 의 월드 범위를 트랜스폼으로 직접 계산한다. <c>collider.bounds</c> 는 물리 등록 전(Awake 등)이나 꺼져 있을 때 비어 있을 수 있다.
    /// </summary>
    public static Bounds WorldBounds(BoxCollider box)
    {
        Transform t = box.transform;
        Vector3 center = t.TransformPoint(box.center);
        Vector3 ax = t.TransformVector(new Vector3(box.size.x, 0f, 0f));
        Vector3 ay = t.TransformVector(new Vector3(0f, box.size.y, 0f));
        Vector3 az = t.TransformVector(new Vector3(0f, 0f, box.size.z));
        Vector3 size = new Vector3(
            Mathf.Abs(ax.x) + Mathf.Abs(ay.x) + Mathf.Abs(az.x),
            Mathf.Abs(ax.y) + Mathf.Abs(ay.y) + Mathf.Abs(az.y),
            Mathf.Abs(ax.z) + Mathf.Abs(ay.z) + Mathf.Abs(az.z));
        return new Bounds(center, size);
    }

    // ───────────── 만들기

    private struct Blocker
    {
        public Vector2 Center;
        public Vector2 AxisA;   // 수평 단위 벡터
        public Vector2 AxisB;
        public float HalfA;
        public float HalfB;
        public float MinY;
        public float MaxY;
        public bool IsDoor;

        public float Length => Mathf.Max(HalfA, HalfB) * 2f;
        public bool MayBeFurniture => !IsDoor && Length <= FurnitureMaxLength;
    }

    private static readonly List<Blocker> BlockerBuffer = new List<Blocker>(256);

    /// <summary>
    /// <paramref name="start"/>(장치 위치)가 들어 있는 방을 구한다. <paramref name="clip"/> 이 있으면 그 상자의 수평 범위 안에서만 찾는다.
    /// 방을 못 찾으면(장치가 벽 속이거나 너무 좁음) null.
    /// </summary>
    public static RoomShape Build(Vector3 start, Bounds? clip)
    {
        Rect area = clip.HasValue
            ? Rect.MinMaxRect(clip.Value.min.x, clip.Value.min.z, clip.Value.max.x, clip.Value.max.z)
            : new Rect(start.x - DefaultSearchRadius, start.z - DefaultSearchRadius, DefaultSearchRadius * 2f, DefaultSearchRadius * 2f);

        int nx = Mathf.Clamp(Mathf.CeilToInt(area.width / CellSize), 1, MaxCellsPerAxis);
        int nz = Mathf.Clamp(Mathf.CeilToInt(area.height / CellSize), 1, MaxCellsPerAxis);
        float originX = area.xMin;
        float originZ = area.yMin;

        CollectBlockers(BlockerBuffer, area);

        float floorY = FindFloor(BlockerBuffer, start.y);
        float sliceY = floorY + SliceHeight;

        bool[] blocked = new bool[nx * nz];
        bool[] walls = new bool[nx * nz]; // blocked 가운데 가구일 리 없는 것(긴 벽·문)만

        for (int b = BlockerBuffer.Count - 1; b >= 0; b--)
        {
            Blocker blocker = BlockerBuffer[b];

            if (sliceY < blocker.MinY || sliceY > blocker.MaxY)
            {
                BlockerBuffer.RemoveAt(b);
                continue;
            }

            Rasterize(blocker, blocked, originX, originZ, nx, nz);

            if (!blocker.MayBeFurniture)
            {
                Rasterize(blocker, walls, originX, originZ, nx, nz);
                BlockerBuffer.RemoveAt(b);
            }
        }

        // 시작 칸이 벽 속이면 가까운 빈칸에서 시작한다.
        int si = Mathf.FloorToInt((start.x - originX) / CellSize);
        int sj = Mathf.FloorToInt((start.z - originZ) / CellSize);

        if (!FindFreeCell(blocked, nx, nz, ref si, ref sj))
        {
            BlockerBuffer.Clear();
            return null;
        }

        bool[] inside = new bool[nx * nz];
        bool leaked = false;
        Queue<int> queue = new Queue<int>(256);
        inside[sj * nx + si] = true;
        queue.Enqueue(sj * nx + si);

        while (queue.Count > 0)
        {
            int index = queue.Dequeue();
            int i = index % nx;
            int j = index / nx;

            for (int d = 0; d < 4; d++)
            {
                int ni = i + (d == 0 ? 1 : d == 1 ? -1 : 0);
                int nj = j + (d == 2 ? 1 : d == 3 ? -1 : 0);

                if (ni < 0 || nj < 0 || ni >= nx || nj >= nz)
                {
                    leaked = true;
                    continue;
                }

                int next = nj * nx + ni;

                if (inside[next] || blocked[next])
                {
                    continue;
                }

                inside[next] = true;
                queue.Enqueue(next);
            }
        }

        IncludeFurniture(inside, blocked, walls, originX, originZ, nx, nz);
        BlockerBuffer.Clear();

        // 벽에 바짝 붙어 선 플레이어도 방 안이 되게, 맞닿은 벽 칸을 한 칸 포함한다(벽 너머로는 넘어가지 않는다).
        bool[] grown = (bool[])inside.Clone();

        for (int j = 0; j < nz; j++)
        {
            for (int i = 0; i < nx; i++)
            {
                if (!inside[j * nx + i])
                {
                    continue;
                }

                if (i + 1 < nx && blocked[j * nx + i + 1]) grown[j * nx + i + 1] = true;
                if (i - 1 >= 0 && blocked[j * nx + i - 1]) grown[j * nx + i - 1] = true;
                if (j + 1 < nz && blocked[(j + 1) * nx + i]) grown[(j + 1) * nx + i] = true;
                if (j - 1 >= 0 && blocked[(j - 1) * nx + i]) grown[(j - 1) * nx + i] = true;
            }
        }

        RoomShape shape = new RoomShape(originX, originZ, nx, nz, grown, floorY, leaked);
        return shape.CellCount >= MinCells ? shape : null;
    }

    private static void CollectBlockers(List<Blocker> output, Rect area)
    {
        output.Clear();
        Collider[] colliders = Object.FindObjectsByType<Collider>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);

        for (int c = 0; c < colliders.Length; c++)
        {
            Collider collider = colliders[c];
            Vector3 localCenter;
            Vector3 localSize;

            if (collider is BoxCollider box)
            {
                localCenter = box.center;
                localSize = box.size;
            }
            else if (collider is MeshCollider meshCollider && meshCollider.sharedMesh != null)
            {
                localCenter = meshCollider.sharedMesh.bounds.center;
                localSize = meshCollider.sharedMesh.bounds.size;
            }
            else
            {
                continue;
            }

            if (collider.isTrigger)
            {
                continue;
            }

            // 문은 열려 있어(콜라이더가 꺼져) 있어도 벽으로 친다.
            bool isDoor = collider.GetComponentInParent<ControllableWall>() != null;

            if (!isDoor)
            {
                if (!collider.enabled || collider.GetComponentInParent<NetworkObject>() != null)
                {
                    continue;
                }

                Rigidbody body = collider.attachedRigidbody;

                if (body != null && !body.isKinematic)
                {
                    continue;
                }
            }

            AddBlocker(output, area, collider.transform, localCenter, localSize, isDoor);
        }

        // 본부 도킹 입구는 어느 도킹에 본부가 붙든 항상 벽으로 친다(꺼진 Blocker 포함).
        // 본부는 맵 공간이 아니라서, 열린 도킹으로 공간이 본부까지 이어지면 안 된다
        // (이어지면 본부에서 시작하는 플레이어가 그 공간을 바로 '발견'해 버린다).
        DockingPointMarker[] docks = Object.FindObjectsByType<DockingPointMarker>(FindObjectsInactive.Include, FindObjectsSortMode.None);

        for (int d = 0; d < docks.Length; d++)
        {
            Transform blocker = docks[d] != null ? docks[d].transform.Find(HeadquartersDocking.BlockerChildName) : null;

            if (blocker == null)
            {
                continue;
            }

            BoxCollider[] boxes = blocker.GetComponentsInChildren<BoxCollider>(true);

            for (int b = 0; b < boxes.Length; b++)
            {
                if (!boxes[b].isTrigger)
                {
                    AddBlocker(output, area, boxes[b].transform, boxes[b].center, boxes[b].size, true);
                }
            }
        }
    }

    // 콜라이더 상자 하나를 벽 후보로 넣는다. force 면 높이·두께 조건 없이 넣는다(문·도킹 입구).
    private static void AddBlocker(List<Blocker> output, Rect area, Transform t, Vector3 localCenter, Vector3 localSize, bool force)
    {
        Vector3 center = t.TransformPoint(localCenter);
        Vector3 ax = t.TransformVector(new Vector3(localSize.x, 0f, 0f));
        Vector3 ay = t.TransformVector(new Vector3(0f, localSize.y, 0f));
        Vector3 az = t.TransformVector(new Vector3(0f, 0f, localSize.z));

        // 가장 수직인 축을 높이로, 나머지 둘을 수평 축으로.
        Vector3 h1, h2;
        float vx = Verticality(ax), vy = Verticality(ay), vz = Verticality(az);

        if (vy >= vx && vy >= vz) { h1 = ax; h2 = az; }
        else if (vx >= vz) { h1 = ay; h2 = az; }
        else { h1 = ax; h2 = ay; }

        float halfHeight = (Mathf.Abs(ax.y) + Mathf.Abs(ay.y) + Mathf.Abs(az.y)) * 0.5f;
        Vector2 a = new Vector2(h1.x, h1.z);
        Vector2 b = new Vector2(h2.x, h2.z);
        float lengthA = a.magnitude;
        float lengthB = b.magnitude;

        if (!force && (halfHeight * 2f < WallMinHeight || Mathf.Min(lengthA, lengthB) > WallMaxThickness))
        {
            return;
        }

        if (lengthA < 0.0001f || lengthB < 0.0001f)
        {
            return;
        }

        Vector2 center2 = new Vector2(center.x, center.z);
        Vector2 extent = new Vector2(Mathf.Abs(a.x) + Mathf.Abs(b.x), Mathf.Abs(a.y) + Mathf.Abs(b.y)) * 0.5f;

        if (center2.x + extent.x < area.xMin || center2.x - extent.x > area.xMax ||
            center2.y + extent.y < area.yMin || center2.y - extent.y > area.yMax)
        {
            return;
        }

        output.Add(new Blocker
        {
            Center = center2,
            AxisA = a / lengthA,
            AxisB = b / lengthB,
            HalfA = lengthA * 0.5f,
            HalfB = lengthB * 0.5f,
            MinY = center.y - halfHeight,
            MaxY = center.y + halfHeight,
            IsDoor = force
        });
    }

    private static float Verticality(Vector3 axis)
    {
        float length = axis.magnitude;
        return length > 0.0001f ? Mathf.Abs(axis.y) / length : 0f;
    }

    // 장치 아래 바닥 높이: 장치보다 낮은 벽들의 밑면 높이 중, 충분히 많은 벽이 시작하는 가장 높은 값.
    // 천장에 단 장치는 그 층 벽의 밑면을, 위층 벽은 장치보다 높아서 무시된다.
    private static float FindFloor(List<Blocker> blockers, float startY)
    {
        Dictionary<int, int> counts = new Dictionary<int, int>();

        for (int b = 0; b < blockers.Count; b++)
        {
            if (blockers[b].MinY > startY + 0.1f)
            {
                continue;
            }

            int key = Mathf.RoundToInt(blockers[b].MinY * 10f);
            counts.TryGetValue(key, out int count);
            counts[key] = count + 1;
        }

        // 벽 대부분이 시작하는 높이가 바닥이다. 문틀 위 벽처럼 몇 개만 높게 시작하는 것에 속지 않도록,
        // 가장 많은 높이의 1/4 이상이 모인 높이들 중에서 가장 높은 것을 고른다(장치가 2층에 있으면 2층 바닥).
        int maxCount = 0;

        foreach (KeyValuePair<int, int> pair in counts)
        {
            maxCount = Mathf.Max(maxCount, pair.Value);
        }

        int best = int.MinValue;

        foreach (KeyValuePair<int, int> pair in counts)
        {
            if (pair.Value * 4 >= maxCount)
            {
                best = Mathf.Max(best, pair.Key);
            }
        }

        return best == int.MinValue ? startY : best / 10f;
    }

    // 칸 중심이 벽 상자(반 칸 부풀림) 안이면 막힌 칸. 반 칸 부풀려서 얇은 벽·대각선 벽도 빈틈없이 이어진다.
    // except 가 있으면 그 칸은 건드리지 않는다.
    private static void Rasterize(Blocker blocker, bool[] cells, float originX, float originZ, int nx, int nz, bool[] except = null)
    {
        CellRange(blocker, originX, originZ, nx, nz, out int i0, out int i1, out int j0, out int j1);

        for (int j = j0; j <= j1; j++)
        {
            for (int i = i0; i <= i1; i++)
            {
                if ((except == null || !except[j * nx + i]) && Covers(blocker, i, j, originX, originZ))
                {
                    cells[j * nx + i] = true;
                }
            }
        }
    }

    // 방 안에 선 물건(기둥·벽기둥·책장·가벽)과 기둥 뒤에 갇힌 틈을 방에 넣는다. BlockerBuffer 에는 물건일 수 있는 것만 남아 있다.
    private static void IncludeFurniture(bool[] inside, bool[] blocked, bool[] walls, float originX, float originZ, int nx, int nz)
    {
        bool[] pocket = new bool[nx * nz];
        List<int> pockets = CollectPockets(inside, blocked, pocket, nx, nz);

        // 짧은 벽 조각부터 가려낸다. 벽으로 밝혀진 칸은 거기 붙은 벽기둥의 판정에서도 벽이라, 바뀐 것이 없을 때까지 다시 본다.
        for (bool changed = true; changed;)
        {
            changed = false;

            for (int b = BlockerBuffer.Count - 1; b >= 0; b--)
            {
                if (!DividesSpaces(BlockerBuffer[b], inside, blocked, walls, pocket, originX, originZ, nx, nz))
                {
                    continue;
                }

                Rasterize(BlockerBuffer[b], walls, originX, originZ, nx, nz);
                BlockerBuffer.RemoveAt(b);
                changed = true;
            }
        }

        // 남은 것은 방 안의 물건이다. 방에 닿은 것부터 이어서 넣는다.
        for (bool changed = true; changed;)
        {
            changed = false;

            for (int b = BlockerBuffer.Count - 1; b >= 0; b--)
            {
                if (!TouchesRoom(BlockerBuffer[b], inside, walls, originX, originZ, nx, nz))
                {
                    continue;
                }

                Rasterize(BlockerBuffer[b], inside, originX, originZ, nx, nz, walls);
                BlockerBuffer.RemoveAt(b);
                changed = true;
            }

            for (int p = pockets.Count - 1; p >= 0; p--)
            {
                if (HasNeighbor(inside, pockets[p] % nx, pockets[p] / nx, nx, nz))
                {
                    inside[pockets[p]] = true;
                    pockets.RemoveAt(p);
                    changed = true;
                }
            }
        }
    }

    // 너머에 이 방이 아닌 빈칸이 있으면 두 공간을 가르는 벽 조각이다.
    private static bool DividesSpaces(Blocker blocker, bool[] inside, bool[] blocked, bool[] walls, bool[] pocket,
        float originX, float originZ, int nx, int nz)
    {
        bool isPillar = blocker.Length <= PillarMaxLength;
        CellRange(blocker, originX, originZ, nx, nz, out int i0, out int i1, out int j0, out int j1);

        for (int j = j0; j <= j1; j++)
        {
            for (int i = i0; i <= i1; i++)
            {
                if (walls[j * nx + i] || !Covers(blocker, i, j, originX, originZ))
                {
                    continue;
                }

                for (int d = 0; d < 4; d++)
                {
                    int ni = i + (d == 0 ? 1 : d == 1 ? -1 : 0);
                    int nj = j + (d == 2 ? 1 : d == 3 ? -1 : 0);

                    if (ni < 0 || nj < 0 || ni >= nx || nj >= nz)
                    {
                        if (!isPillar)
                        {
                            return true; // 너머를 볼 수 없으면 벽으로 둔다
                        }

                        continue;
                    }

                    int next = nj * nx + ni;

                    if (!inside[next] && !blocked[next] && !(isPillar && pocket[next]))
                    {
                        return true;
                    }
                }
            }
        }

        return false;
    }

    private static bool TouchesRoom(Blocker blocker, bool[] inside, bool[] walls, float originX, float originZ, int nx, int nz)
    {
        CellRange(blocker, originX, originZ, nx, nz, out int i0, out int i1, out int j0, out int j1);

        for (int j = j0; j <= j1; j++)
        {
            for (int i = i0; i <= i1; i++)
            {
                if (!walls[j * nx + i] && Covers(blocker, i, j, originX, originZ) && HasNeighbor(inside, i, j, nx, nz))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool HasNeighbor(bool[] cells, int i, int j, int nx, int nz)
    {
        return (i > 0 && cells[j * nx + i - 1]) || (i + 1 < nx && cells[j * nx + i + 1]) ||
               (j > 0 && cells[(j - 1) * nx + i]) || (j + 1 < nz && cells[(j + 1) * nx + i]);
    }

    // 방에서 닿지 않는 빈칸 가운데 아주 작은 덩어리(방 모서리 기둥 뒤 등)를 모은다.
    private static List<int> CollectPockets(bool[] inside, bool[] blocked, bool[] pocket, int nx, int nz)
    {
        List<int> pockets = new List<int>();
        List<int> group = new List<int>();
        bool[] seen = new bool[nx * nz];

        for (int start = 0; start < seen.Length; start++)
        {
            if (seen[start] || inside[start] || blocked[start])
            {
                continue;
            }

            group.Clear();
            group.Add(start);
            seen[start] = true;
            bool enclosed = true;

            for (int g = 0; g < group.Count; g++)
            {
                int i = group[g] % nx;
                int j = group[g] / nx;

                for (int d = 0; d < 4; d++)
                {
                    int ni = i + (d == 0 ? 1 : d == 1 ? -1 : 0);
                    int nj = j + (d == 2 ? 1 : d == 3 ? -1 : 0);

                    if (ni < 0 || nj < 0 || ni >= nx || nj >= nz)
                    {
                        enclosed = false; // 계산 범위 밖으로 이어진다
                        continue;
                    }

                    int next = nj * nx + ni;

                    if (!seen[next] && !inside[next] && !blocked[next])
                    {
                        seen[next] = true;
                        group.Add(next);
                    }
                }
            }

            if (enclosed && group.Count <= PocketMaxCells)
            {
                pockets.AddRange(group);
            }
        }

        for (int p = 0; p < pockets.Count; p++)
        {
            pocket[pockets[p]] = true;
        }

        return pockets;
    }

    // 벽 상자가 닿을 수 있는 칸 범위.
    private static void CellRange(Blocker blocker, float originX, float originZ, int nx, int nz, out int i0, out int i1, out int j0, out int j1)
    {
        float padA = blocker.HalfA + CellSize * 0.5f;
        float padB = blocker.HalfB + CellSize * 0.5f;
        Vector2 extent = new Vector2(
            Mathf.Abs(blocker.AxisA.x) * padA + Mathf.Abs(blocker.AxisB.x) * padB,
            Mathf.Abs(blocker.AxisA.y) * padA + Mathf.Abs(blocker.AxisB.y) * padB);

        i0 = Mathf.Max(0, Mathf.FloorToInt((blocker.Center.x - extent.x - originX) / CellSize));
        i1 = Mathf.Min(nx - 1, Mathf.FloorToInt((blocker.Center.x + extent.x - originX) / CellSize));
        j0 = Mathf.Max(0, Mathf.FloorToInt((blocker.Center.y - extent.y - originZ) / CellSize));
        j1 = Mathf.Min(nz - 1, Mathf.FloorToInt((blocker.Center.y + extent.y - originZ) / CellSize));
    }

    private static bool Covers(Blocker blocker, int i, int j, float originX, float originZ)
    {
        Vector2 p = new Vector2(originX + (i + 0.5f) * CellSize, originZ + (j + 0.5f) * CellSize) - blocker.Center;

        return Mathf.Abs(Vector2.Dot(p, blocker.AxisA)) <= blocker.HalfA + CellSize * 0.5f &&
               Mathf.Abs(Vector2.Dot(p, blocker.AxisB)) <= blocker.HalfB + CellSize * 0.5f;
    }

    private static bool FindFreeCell(bool[] blocked, int nx, int nz, ref int si, ref int sj)
    {
        for (int r = 0; r <= 4; r++)
        {
            for (int dj = -r; dj <= r; dj++)
            {
                for (int di = -r; di <= r; di++)
                {
                    if (Mathf.Max(Mathf.Abs(di), Mathf.Abs(dj)) != r)
                    {
                        continue;
                    }

                    int i = si + di;
                    int j = sj + dj;

                    if (i >= 0 && j >= 0 && i < nx && j < nz && !blocked[j * nx + i])
                    {
                        si = i;
                        sj = j;
                        return true;
                    }
                }
            }
        }

        return false;
    }
}