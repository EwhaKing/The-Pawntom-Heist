using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 전리품의 전시대. 이 위에 스폰된 아이템은 돌거나 떠 있지 않고 제자리에 똑바로 놓인다.
/// <list type="bullet">
/// <item><b>기대기</b>(기본): 그림처럼 아랫변을 받침에 걸치고 전시대에 기대어 선다.</item>
/// <item><b>받침대</b>(<see cref="plinthStyle"/>): 유리 진열장 안. 물건 바닥의 가운데를 받침대 위에 맞춘다.
/// 보석 집게나 목걸이 쿠션처럼 전용 받침이 필요한 물건은 스스로 가져와 깔고, 그 받침은 물건을 훔쳐 간 뒤에도 남는다.</item>
/// </list>
/// <para>
/// 자세는 <see cref="PickupDisplay"/> 가 이 자리를 찾아 모든 피어에서 똑같이 계산한다(네트워크로 보내지 않는다).
/// 버리거나 죽어서 떨어진 아이템에는 적용하지 않는다.
/// </para>
/// </summary>
[DisallowMultipleComponent]
[AddComponentMenu("Pawntom/Item/Exhibit Stand")]
public sealed class ExhibitStand : MonoBehaviour
{
    private static readonly List<ExhibitStand> ActiveStands = new List<ExhibitStand>(4);

    [Tooltip("아이템 아랫변(받침대 방식이면 바닥) 가운데가 놓일 자리. 앞(+Z)이 보는 사람 쪽이고, 뒤로 기울이면 아이템도 같이 기운다. 비우면 자기 자신")]
    [SerializeField] private Transform anchor;

    [Tooltip("스폰 지점이 전시대 중심에서 수평으로 이 안에 있으면 이 전시대의 아이템으로 본다(m)")]
    [SerializeField, Min(0.05f)] private float claimRadius = 0.5f;

    [Header("받침대 방식")]
    [Tooltip("켜면 물건 바닥의 가운데를 자리에 맞춰 똑바로 세운다(유리 진열장). 끄면 그림처럼 기대어 세운다")]
    [SerializeField] private bool plinthStyle;

    [Tooltip("물건 아래에 깔린 기본 받침대. 넓은 물건에는 늘려 쓰고, 큰 전용 받침이 오면 치운다")]
    [SerializeField] private Transform plinth;

    [Tooltip("기본 받침대 윗면의 지름(m). 물건에 맞춰 늘릴 때의 기준")]
    [SerializeField, Min(0.05f)] private float plinthSize = 0.6f;

    private GameObject _mount;

    public Transform Anchor => anchor != null ? anchor : transform;

    /// <summary>그림처럼 기대어 세우는 전시대인가. 아니면 받침대 위에 똑바로 세운다.</summary>
    public bool LeansBack => !plinthStyle;

    /// <summary>
    /// 받침을 이 물건에 맞게 차리고, 물건 바닥 가운데가 놓일 자리를 돌려준다.
    /// </summary>
    /// <param name="mountPrefab">물건 전용 받침(없으면 null)</param>
    /// <param name="mountHeight">전용 받침 바닥에서 물건 바닥까지의 높이(m)</param>
    /// <param name="clearPlinth">기본 받침대를 치우고 진열장 바닥에 바로 놓는다</param>
    /// <param name="footprint">기본 받침대 윗면을 맞출 크기(가로, 깊이 m). 0 이면 그대로</param>
    public Vector3 SetOut(GameObject mountPrefab, float mountHeight, bool clearPlinth, Vector2 footprint)
    {
        if (_mount != null)
        {
            Destroy(_mount);
            _mount = null;
        }

        if (plinth != null)
        {
            plinth.gameObject.SetActive(!clearPlinth);
            plinth.localScale = new Vector3(
                footprint.x > 0f ? footprint.x / plinthSize : 1f, 1f,
                footprint.y > 0f ? footprint.y / plinthSize : 1f);
        }

        Transform seat = clearPlinth ? transform : Anchor;

        if (mountPrefab == null)
        {
            return seat.position;
        }

        _mount = Instantiate(mountPrefab, seat.position, seat.rotation, transform);
        return seat.position + seat.up * mountHeight;
    }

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

    /// <summary>
    /// 이 자리에 정확히 올려놓은 물건의 전시대(금고 속 캣닢 받침). 근처 바닥에 버린 물건은 해당하지 않는다.
    /// </summary>
    public static ExhibitStand FindUnder(Vector3 itemPosition)
    {
        const float reach = 0.12f;
        ExhibitStand stand = Find(itemPosition);
        return stand != null && (stand.Anchor.position - itemPosition).sqrMagnitude <= reach * reach ? stand : null;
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
