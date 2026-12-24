using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 그림처럼 세워서 보여 줄 전리품의 전시대. 이 위에 스폰된 아이템은 눕거나 돌지 않고 전시대에 기대어 선다.
/// <para>
/// 로직은 없다. 자세는 <see cref="PickupDisplay"/> 가 이 자리를 찾아 모든 피어에서 똑같이 계산한다(네트워크로 보내지 않는다).
/// 버리거나 죽어서 떨어진 아이템에는 적용하지 않는다.
/// </para>
/// </summary>
[DisallowMultipleComponent]
[AddComponentMenu("Pawntom/Item/Exhibit Stand")]
public sealed class ExhibitStand : MonoBehaviour
{
    private static readonly List<ExhibitStand> ActiveStands = new List<ExhibitStand>(4);

    [Tooltip("아이템 아랫변 가운데가 놓일 자리. 앞(+Z)이 보는 사람 쪽이고, 뒤로 기울이면 아이템도 같이 기운다. 비우면 자기 자신")]
    [SerializeField] private Transform anchor;

    [Tooltip("스폰 지점이 전시대 중심에서 수평으로 이 안에 있으면 이 전시대의 아이템으로 본다(m)")]
    [SerializeField, Min(0.05f)] private float claimRadius = 0.5f;

    public Transform Anchor => anchor != null ? anchor : transform;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        ActiveStands.Clear();
    }

    /// <summary>이 자리에 놓인 아이템을 세워 둘 전시대. 없으면 null.</summary>
    public static ExhibitStand Find(Vector3 itemPosition)
    {
        ExhibitStand best = null;
        float bestSqr = float.MaxValue;

        for (int i = 0; i < ActiveStands.Count; i++)
        {
            ExhibitStand stand = ActiveStands[i];
            Vector3 offset = stand.transform.position - itemPosition;
            float sqr = offset.x * offset.x + offset.z * offset.z;

            if (sqr <= stand.claimRadius * stand.claimRadius && sqr < bestSqr)
            {
                best = stand;
                bestSqr = sqr;
            }
        }

        return best;
    }

    private void OnEnable()
    {
        if (!ActiveStands.Contains(this))
        {
            ActiveStands.Add(this);
        }
    }

    private void OnDisable()
    {
        ActiveStands.Remove(this);
    }

    private void OnDrawGizmosSelected()
    {
        Transform a = Anchor;
        Gizmos.color = new Color(0.3f, 0.8f, 1f, 0.9f);
        Gizmos.DrawLine(a.position, a.position + a.up * 1.5f);
        Gizmos.DrawLine(a.position, a.position + a.forward * 0.6f);
    }
}
