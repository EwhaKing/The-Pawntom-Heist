using System;
using Fusion;
using UnityEngine;

/// <summary>
/// NetworkItem
///
/// 담당:
/// - 월드에 존재하는 네트워크 아이템 정보 관리
/// - 해당 아이템의 itemId 저장
/// - 아이템이 이미 획득되었는지 여부 관리
/// - SpawnManager가 생성한 아이템의 초기 데이터 설정
///
/// 참고:
/// - NetworkObject가 붙은 월드 아이템 프리팹 컴포넌트에 추가해야 함 (중요)
/// - Runner.Spawn으로 생성되는 아이템 오브젝트에 사용
/// - itemId를 통해 ItemDatabase의 ItemData와 연결됨
/// 
/// </summary>
public class NetworkItem : NetworkBehaviour
{
    [Networked] public int ItemId { get; set; }
    [Networked] public NetworkBool IsPickedUp { get; set; }
    [Networked] public NetworkBool IsDeathDrop { get; private set; }
    [Networked] private Vector3 DropPosition { get; set; }
    [Networked] private Quaternion DropRotation { get; set; }
    // 스폰 위치·회전. NetworkTransform 이 없는 아이템은 Runner.Spawn 의 위치·회전이 클라이언트에 전달되지 않아
    // (프리팹에 저장된 자리에 나타난다) 호스트가 정한 자세를 직접 복제한다.
    [Networked] private NetworkBool HasSpawnPose { get; set; }
    [Networked] private Vector3 SpawnPosition { get; set; }
    [Networked] private Quaternion SpawnRotation { get; set; }
    // 드롭 크기 배율(프리팹 스케일 대비). 호스트가 1인칭 버리기 연출과 같은 계산(InventoryManager.PrefabFootprint)으로 정해
    // 모든 피어가 같은 값을 쓴다. 0 이면(옛 호출) 아래 Spawned 의 경계 계산으로 정한다.
    [Networked] private float DropScale { get; set; }
    private Vector3 _prefabScale;

    /// <summary>드롭된 아이템의 가장 긴 변(m). 드롭 자리 계산(InventoryManager)도 같은 값으로 크기를 맞춘다.</summary>
    public const float DropItemSize = 0.45f;

    /// <summary>드롭된 아이템 콜라이더 바닥과 땅 사이 여유(m). 버리기 연출의 내려놓는 높이도 같은 값을 쓴다.</summary>
    public const float DropGroundClearance = 0.02f;

    /// <summary>
    /// 드롭 아이템이 이 피어에 막 생겼다(자세·크기 적용 직후). 1인칭 버리기 연출이 손에서 내려놓던 복제물을
    /// 같은 프레임에 치워 두 개가 겹쳐 보이지 않게 하는 데 쓴다. 연출 전용이며 판정에 쓰지 않는다.
    /// </summary>
    public static event Action<NetworkItem> DropSpawned;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => DropSpawned = null;

    private void Awake() => _prefabScale = transform.localScale;

    /// <summary>
    /// 호스트의 onBeforeSpawned 에서 호출. 아이템 ID 와 스폰 자세를 정해 모든 피어가 같은 자리에서 시작하게 한다.
    /// </summary>
    public void InitializeSpawn(int itemId, Vector3 position, Quaternion rotation)
    {
        ItemId = itemId;
        IsPickedUp = false;
        SpawnPosition = position;
        SpawnRotation = rotation;
        HasSpawnPose = true;
    }

    /// <summary>
    /// 호스트의 onBeforeSpawned에서 호출. NetworkTransform 없는 아이템도 위치를 복제합니다.
    /// dropScale 은 프리팹 스케일에 곱할 배율(0 이하면 Spawned 에서 경계로 계산).
    /// </summary>
    public void InitializeDeathDrop(int itemId, Vector3 position, Quaternion rotation, float dropScale = 0f)
    {
        ItemId = itemId;
        IsPickedUp = false;
        IsDeathDrop = true;
        DropPosition = position;
        DropRotation = rotation;
        DropScale = dropScale > 0f && !float.IsNaN(dropScale) && !float.IsInfinity(dropScale) ? dropScale : 0f;
    }

    public override void Spawned()
    {
        transform.localScale = _prefabScale;

        if (!IsDeathDrop)
        {
            // 호스트가 정한 스폰 자세를 모든 피어에 적용한다(씬에 미리 놓인 아이템은 HasSpawnPose 가 꺼져 있어 건드리지 않는다).
            if (HasSpawnPose)
            {
                transform.SetPositionAndRotation(SpawnPosition, SpawnRotation);
            }

            return;
        }

        transform.SetPositionAndRotation(DropPosition, DropRotation);
        // Collider.bounds 는 Physics.SyncTransforms 전에는 갱신되지 않는다. 위치·크기를 바꾼 뒤에는 반드시 동기화하고 읽는다.
        // (안 하면 크기를 줄이기 전의 낡은 경계로 높이를 보정해, 12배 스케일 프리팹인 캣닢이 12m 공중에 뜬다)
        Physics.SyncTransforms();

        // 기존 아이템 프리팹은 이전 맵 스케일을 사용합니다. 드롭은 현재 캐릭터 크기에 맞춥니다.
        // 호스트가 정한 배율이 있으면 그대로 쓴다. 회전된 월드 경계로 다시 재면 놓인 각도마다 크기가 달라져
        // 손에서 내려놓던 연출(같은 배율)과 크기가 어긋났다.
        if (DropScale > 0f)
        {
            transform.localScale = _prefabScale * DropScale;
            Physics.SyncTransforms();
        }

        if (TryGetBounds(out Bounds bounds))
        {
            if (DropScale <= 0f)
            {
                float size = Mathf.Max(bounds.size.x, Mathf.Max(bounds.size.y, bounds.size.z));
                if (size > 0.001f) transform.localScale *= DropItemSize / size;
                Physics.SyncTransforms();
                TryGetBounds(out bounds);
            }

            transform.position += Vector3.up * (DropPosition.y - bounds.min.y + DropGroundClearance);
        }

        DropSpawned?.Invoke(this);
    }

    private bool TryGetBounds(out Bounds bounds)
    {
        bounds = default;
        bool found = false;
        foreach (Collider collider in GetComponentsInChildren<Collider>())
        {
            if (!collider.enabled || collider.isTrigger) continue;
            if (!found) bounds = collider.bounds;
            else bounds.Encapsulate(collider.bounds);
            found = true;
        }
        return found;
    }

    // <summary>
    // 아이템 초기화
    // ItemSpawnManager에서 Runner.Spawn 직후 호출
    // </summary>
    public void Init(int itemId)
    {
        if(!Object.HasStateAuthority)
            return;

        // 월드안에서 아이템이 어떤 아이템인지 ID 저장
        ItemId = itemId;

        // 처음 생성된 아이템은 PickUp(획득)되지 않은 상태
        IsPickedUp = false;

        Debug.Log($"[NetworkItem] Init ItemId={ItemId}");
    }
}
