using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// CCTV 지도에서 가릴 "닫힌 공간" 하나(방 하나, 복도 한 구간).
/// <para>
/// 이 오브젝트를 그 방(복도) 안에 놓기만 하면, 벽·격벽으로 막힌 공간 전체를 <see cref="RoomShape"/> 로 계산해
/// 본부 지도에 검은 가림막 + ? 표시 하나로 덮는다(<see cref="TerminalHiddenSpaceLayer"/>). 연결된 구역(<see cref="DiscoverableArea"/>)이 발견되면 사라진다.
/// 한 구역이 여러 공간으로 이뤄지면 공간마다 하나씩 둔다. 가림막 UI 를 손으로 배치할 필요가 없다.
/// </para>
/// <list type="bullet">
/// <item><b>구역</b>: <see cref="area"/> 를 비우면 부모에서 찾는다 — 그래서 Area_01 같은 구역 오브젝트의 자식으로 두면 연결이 따로 필요 없다.</item>
/// <item><b>범위 제한</b>: 문 없이 뚫린 출입구가 있으면 공간이 옆 복도로 이어져 버린다. 같은 오브젝트에 BoxCollider 를 붙이면 그 안에서만 계산한다
///   (박스는 공간보다 넉넉하게, 뚫린 쪽 면만 출입구 선에 맞춘다). 박스는 트리거로 바뀌어 아무것도 막지 않는다.</item>
/// <item><b>들어가면 발견</b>: <see cref="discoverOnEnter"/> 를 켜면 플레이어가 이 공간(박스가 아니라 벽으로 잘린 모양) 안에 들어갈 때 구역이 발견된다.
///   손으로 맞춘 DiscoveryZone 박스처럼 복도를 지나가다 닿는 일이 없다. 판정은 상태 권한(호스트)만 한다.</item>
/// </list>
/// 씬에서 선택하면 계산된 공간이 어두운 색으로 보인다.
/// </summary>
[DisallowMultipleComponent]
public sealed class MapHiddenSpace : MonoBehaviour
{
    [Tooltip("이 공간이 속한 구역. 비우면 부모 오브젝트에서 찾는다")]
    [SerializeField] private DiscoverableArea area;

    [Tooltip("플레이어가 이 공간 안에 들어오면 구역을 발견 처리한다")]
    [SerializeField] private bool discoverOnEnter;

    private const float DiscoverCheckInterval = 0.2f;

    private static readonly List<MapHiddenSpace> ActiveSpaces = new List<MapHiddenSpace>();

    /// <summary>씬에 켜져 있는 모든 공간.</summary>
    public static IReadOnlyList<MapHiddenSpace> Active => ActiveSpaces;

    private RoomShape _shape;
    private bool _shapeBuilt;
    private float _nextCheck;
    private bool _warnedNoArea;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        ActiveSpaces.Clear();
    }

    public DiscoverableArea Area
    {
        get
        {
            if (area == null)
            {
                area = GetComponentInParent<DiscoverableArea>(true);
            }

            return area;
        }
    }

    /// <summary>지금 가려야 하는가 = 구역이 있고 아직 발견되지 않았다.</summary>
    public bool IsHidden
    {
        get
        {
            DiscoverableArea target = Area;

            if (target == null)
            {
                if (!_warnedNoArea)
                {
                    _warnedNoArea = true;
                    Debug.LogWarning($"[MapHiddenSpace] {name}: 구역(DiscoverableArea)이 연결되지 않아 가리지 않습니다. Area 를 넣거나 구역 오브젝트의 자식으로 옮기세요.", this);
                }

                return false;
            }

            return !target.IsDiscovered;
        }
    }

    /// <summary>벽·격벽으로 막힌 공간 모양(처음 쓸 때 한 번 계산). 못 찾으면 null.</summary>
    public RoomShape Shape
    {
        get
        {
            if (!_shapeBuilt)
            {
                _shapeBuilt = true;
                _shape = BuildShape();

                if (_shape == null)
                {
                    Debug.LogWarning($"[MapHiddenSpace] {name}: 공간을 찾지 못했습니다. 오브젝트가 벽 속이나 맵 밖에 있지 않은지 확인하세요.", this);
                }
                else if (_shape.Leaked && GetComponent<BoxCollider>() == null)
                {
                    Debug.LogWarning($"[MapHiddenSpace] {name}: 공간이 벽·격벽으로 다 막혀 있지 않아 반경 {RoomShape.DefaultSearchRadius}m 에서 잘랐습니다. " +
                                     "뚫린 출입구가 있으면 BoxCollider 를 붙여 범위를 정해 주세요.", this);
                }
            }

            return _shape;
        }
    }

    private RoomShape BuildShape()
    {
        BoxCollider limit = GetComponent<BoxCollider>();
        Bounds? clip = limit != null && limit.enabled ? RoomShape.WorldBounds(limit) : (Bounds?)null;
        return RoomShape.Build(transform.position, clip);
    }

    /// <summary>그 위치가 아직 가려진 공간 안인가(적 마커 숨김 등).</summary>
    public static bool IsHiddenAt(Vector3 worldPosition)
    {
        for (int i = 0; i < ActiveSpaces.Count; i++)
        {
            MapHiddenSpace space = ActiveSpaces[i];

            if (space != null && space.IsHidden && space.Shape != null && space.Shape.Contains(worldPosition))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 격벽이 아직 가려진 곳에 있는가 — 격벽 양쪽(앞뒤 1m)이 모두 가려진 공간이면 true.
    /// 한쪽이라도 열린 공간에 닿아 있으면 false 라서, 열린 복도에서 안 열린 방으로 들어가는 격벽은 조작할 수 있다(진행이 막히지 않게).
    /// </summary>
    public static bool IsDoorHidden(Vector3 sideA, Vector3 sideB)
    {
        return IsHiddenAt(sideA) && IsHiddenAt(sideB);
    }

    /// <summary>격벽 문짝 콜라이더(꺼져 있어도)로 앞뒤 1m 지점을 구한다.</summary>
    public static bool TryGetDoorSides(ControllableWall wall, out Vector3 sideA, out Vector3 sideB)
    {
        sideA = sideB = Vector3.zero;

        if (wall == null)
        {
            return false;
        }

        BoxCollider[] boxes = wall.GetComponentsInChildren<BoxCollider>(true);
        float best = 0f;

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
            ax.y = 0f;
            az.y = 0f;
            Vector3 along = ax.sqrMagnitude >= az.sqrMagnitude ? ax : az;

            if (along.magnitude <= best)
            {
                continue;
            }

            best = along.magnitude;
            Vector3 normal = new Vector3(-along.z, 0f, along.x).normalized;
            sideA = center + normal;
            sideB = center - normal;
        }

        return best > 0f;
    }

    private void Awake()
    {
        BoxCollider limit = GetComponent<BoxCollider>();

        if (limit != null)
        {
            limit.isTrigger = true; // 범위 표시일 뿐 — 플레이어를 막지 않게
        }
    }

    private void OnEnable()
    {
        if (!ActiveSpaces.Contains(this))
        {
            ActiveSpaces.Add(this);
        }
    }

    private void OnDisable()
    {
        ActiveSpaces.Remove(this);
    }

    private void Update()
    {
        if (!discoverOnEnter || Time.time < _nextCheck)
        {
            return;
        }

        _nextCheck = Time.time + DiscoverCheckInterval;
        DiscoverableArea target = Area;

        if (target == null || target.IsDiscovered || !target.CanDecideDiscovery || Shape == null)
        {
            return;
        }

        for (int i = 0; i < PlayerTarget.AllTargets.Count; i++)
        {
            PlayerTarget player = PlayerTarget.AllTargets[i];

            if (player != null && Shape.Contains(player.transform.position + Vector3.up * 0.1f))
            {
                Debug.Log($"[MapHiddenSpace] 플레이어가 {name} 에 들어와 구역을 발견했습니다.");
                target.Discover();
                return;
            }
        }
    }

#if UNITY_EDITOR
    private RoomShape _gizmoShape;
    private double _gizmoBuiltAt = -10d;

    private void OnDrawGizmosSelected()
    {
        Color color = new Color(0.05f, 0.05f, 0.05f, 0.55f);

        if (Application.isPlaying)
        {
            Shape?.DrawGizmos(color);
            return;
        }

        if (UnityEditor.EditorApplication.timeSinceStartup - _gizmoBuiltAt > 0.5d)
        {
            _gizmoBuiltAt = UnityEditor.EditorApplication.timeSinceStartup;
            _gizmoShape = BuildShape();
        }

        _gizmoShape?.DrawGizmos(color);
    }
#endif
}