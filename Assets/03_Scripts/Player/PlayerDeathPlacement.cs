using UnityEngine;
using Fusion;

/// <summary>드롭과 사망 흔적이 플레이어/적/다른 아이템 위가 아닌 바닥에 놓이게 합니다.</summary>
public static class PlayerDeathPlacement
{
    private const float ProbeHeight = 0.75f;
    private const float WallClearance = 0.25f; // 드롭 아이템 크기(NetworkItem.DropItemSize)의 절반 남짓

    /// <summary>
    /// center 둘레로 흩어 놓을 자리. 그 사이에 벽이나 닫힌 문이 있으면 그 앞에서 멈춘다 —
    /// 벽 속이나 옆방에 놓인 캣닢·열쇠는 다시 주울 수 없다.
    /// </summary>
    public static Vector3 ScatterPoint(Vector3 center, Vector3 offset, Transform owner)
    {
        float distance = offset.magnitude;
        if (distance < 0.001f) return center;

        Vector3 direction = offset / distance;
        RaycastHit[] hits = Physics.RaycastAll(center + Vector3.up * ProbeHeight,
            direction, distance + WallClearance, ~0, QueryTriggerInteraction.Ignore);
        foreach (RaycastHit hit in hits)
        {
            if (hit.collider.transform.IsChildOf(owner) ||
                hit.collider.GetComponentInParent<CharacterController>() != null ||
                hit.collider.GetComponentInParent<Pawntom.Enemy.Authoring.EnemyAgent>() != null ||
                hit.collider.GetComponentInParent<NetworkItem>() != null) continue;
            distance = Mathf.Min(distance, Mathf.Max(0f, hit.distance - WallClearance));
        }
        return center + direction * distance;
    }

    public static Vector3 GroundPoint(Vector3 position, Transform owner, out Vector3 normal)
    {
        normal = Vector3.up;
        RaycastHit[] hits = Physics.RaycastAll(position + Vector3.up * ProbeHeight,
            Vector3.down, 30f, ~0, QueryTriggerInteraction.Ignore);
        float closest = float.MaxValue;
        Vector3 result = position;
        foreach (RaycastHit hit in hits)
        {
            if (hit.collider.transform.IsChildOf(owner) ||
                hit.collider.GetComponentInParent<NetworkObject>() != null ||
                Vector3.Dot(hit.normal, Vector3.up) < 0.5f || hit.distance >= closest) continue;
            closest = hit.distance;
            result = hit.point;
            normal = hit.normal;
        }
        return result;
    }
}
