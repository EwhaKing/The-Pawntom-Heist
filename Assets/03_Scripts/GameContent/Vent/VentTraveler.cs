using System.Collections.Generic;
using Pawntom.Enemy.Authoring;
using Pawntom.Stage;
using UnityEngine;

/// <summary>
/// 덕트 출입의 물리 쪽 도우미: 시야 가림, 비어 있는 도착 자리, 몸 옮기기. <see cref="PlayerController"/> 가 하나씩 갖는다.
/// 진행 상태는 PlayerController 의 [Networked] 값이고, 여기에는 이 피어의 충돌 무시 여부만 둔다. 버퍼를 재사용해 GC 할당이 없다.
/// </summary>
public sealed class VentTraveler
{
    private const float FloorSearch = 0.35f;     // 지정한 서는 점과 실제 바닥의 높이 차이 허용(m)
    private const float SettleSearch = 8f;
    private const float MinFloorNormalY = 0.7f;
    private const float OccupancyRadius = 0.9f;  // 벽에 살짝 닿는 것은 막힘으로 보지 않는다
    private const float MinDistance = 0.01f;
    private const float CrawlHeight = 0.85f;     // 기는 몸의 충돌체 높이(m). 덕트 안쪽 높이는 1.05m

    private readonly Transform _body;
    private readonly CharacterController _controller;
    private readonly RaycastHit[] _hits = new RaycastHit[16];
    private readonly Collider[] _overlaps = new Collider[16];
    private readonly Dictionary<EnemyAgent, Collider[]> _enemyBodies = new Dictionary<EnemyAgent, Collider[]>(8);
    private readonly float _standingHeight;
    private readonly Vector3 _standingCenter;
    private readonly float _crawlHeight;
    private readonly Vector3 _crawlCenter;
    private bool _enemyBodiesIgnored;
    private bool _crawling;

    public VentTraveler(Transform body, CharacterController controller)
    {
        _body = body;
        _controller = controller;

        // 발 위치(충돌체 아래 끝)는 그대로 두고 키만 줄인다. 캡슐은 지름보다 낮아질 수 없다.
        _standingHeight = controller.height;
        _standingCenter = controller.center;
        _crawlHeight = Mathf.Clamp(CrawlHeight / Mathf.Max(0.0001f, body.lossyScale.y), controller.radius * 2f, _standingHeight);
        _crawlCenter = _standingCenter + Vector3.down * ((_standingHeight - _crawlHeight) * 0.5f);
    }

    private float Radius
    {
        get { return _controller.radius * _body.lossyScale.x; }
    }

    private float HalfHeight(bool crawling)
    {
        return (crawling ? _crawlHeight : _standingHeight) * _body.lossyScale.y * 0.5f;
    }

    private float CenterHeight(bool crawling)
    {
        return (crawling ? _crawlCenter.y : _standingCenter.y) * _body.lossyScale.y;
    }

    /// <summary>
    /// 바닥 표면에서 피벗까지의 높이. CharacterController 는 바닥에서 skinWidth 만큼 떠서 선다. 자세와 상관없이 같다.
    /// </summary>
    public float PivotAboveFloor
    {
        get { return HalfHeight(false) - CenterHeight(false) + _controller.skinWidth; }
    }

    /// <summary>
    /// 충돌체를 기는 키 / 선 키로 바꾼다. 이동 단계([Networked])를 보고 매 틱 부르므로 되돌려 다시 돌려도 맞는 키로 움직인다.
    /// </summary>
    public void SetCrawling(bool crawling)
    {
        if (_crawling == crawling)
        {
            return;
        }

        _crawling = crawling;
        _controller.height = crawling ? _crawlHeight : _standingHeight;
        _controller.center = crawling ? _crawlCenter : _standingCenter;
    }

    /// <summary>
    /// 덕트 안에서 바닥의 적 몸에 막히지 않게 한다. 적의 크기나 덕트 높이가 바뀌어 충돌체가 덕트에 닿더라도 길이 막히지 않는다.
    /// 덕트 안에 있는 동안 매 틱 다시 걸고(늦게 스폰된 적 포함), 나오면 한 번 되돌린다.
    /// 컨트롤러를 껐다 켜는 것만으로는 무시 설정이 풀리지 않는다. 적마다 충돌체는 한 번만 찾는다.
    /// </summary>
    public void SetEnemyBodiesIgnored(bool ignored)
    {
        if (!ignored && !_enemyBodiesIgnored)
        {
            return;
        }

        _enemyBodiesIgnored = ignored;
        IReadOnlyList<EnemyAgent> enemies = EnemyAgent.Active;

        for (int i = 0; i < enemies.Count; i++)
        {
            EnemyAgent enemy = enemies[i];

            if (enemy == null)
            {
                continue;
            }

            if (!_enemyBodies.TryGetValue(enemy, out Collider[] bodies))
            {
                bodies = enemy.GetComponentsInChildren<Collider>(true);
                _enemyBodies.Add(enemy, bodies);
            }

            for (int k = 0; k < bodies.Length; k++)
            {
                if (bodies[k] != null && bodies[k].enabled && bodies[k].gameObject.activeInHierarchy)
                {
                    Physics.IgnoreCollision(_controller, bodies[k], ignored);
                }
            }
        }
    }

    /// <summary>벽 앞 서는 점까지 벽·문이 가리지 않는가(눈높이로 잰다). 사람·적은 가림이 아니다.</summary>
    public bool HasClearPath(Vector3 eye, VentGrille grille)
    {
        Vector3 floor = grille.FloorPoint;
        Vector3 delta = new Vector3(floor.x, eye.y, floor.z) - eye;
        float distance = delta.magnitude;
        return distance < MinDistance || !IsPathBlocked(eye, delta / distance, distance, null);
    }

    /// <summary>입구 아래 벽의 이 자리(피벗)에 선 키로 매달릴 수 있는가. 다른 플레이어가 매달려 있으면 안 된다.</summary>
    public bool CanHangAt(Vector3 pivot)
    {
        return !IsOccupied(pivot, false);
    }

    /// <summary>바로 아래 바닥에 내려놓는다(입구를 넘다가 사망한 몸이 공중에 남지 않게).</summary>
    public void SettleOnFloor()
    {
        Vector3 center = _body.position + Vector3.up * CenterHeight(false);

        if (TryFindFloor(center, SettleSearch, out float floorY))
        {
            SetPosition(new Vector3(_body.position.x, floorY + PivotAboveFloor, _body.position.z));
        }
    }

    /// <summary>
    /// 서는 점 근처에서 몸이 들어갈 빈 자리를 찾는다. 다른 플레이어가 서 있으면 둘레의 다음 자리를 고른다.
    /// </summary>
    /// <param name="floorPoint">바닥 표면의 점.</param>
    /// <param name="yaw">그릴의 수평 회전각(도).</param>
    /// <param name="inDuct">덕트 안의 자리다. 기는 키로 재고, 바닥의 적은 자리를 막은 것으로 보지 않는다.</param>
    /// <param name="pivot">찾은 자리의 플레이어 피벗 위치.</param>
    public bool TryFindLanding(Vector3 floorPoint, float yaw, bool inDuct, out Vector3 pivot)
    {
        Quaternion rotation = Quaternion.Euler(0f, yaw, 0f);
        Vector3 bodyOffset = Vector3.up * (PivotAboveFloor + CenterHeight(inDuct));
        Vector3 origin = floorPoint + bodyOffset;

        for (int i = 0; i < VentTravelRule.LandingCandidateCount; i++)
        {
            Vector3 offset = rotation * LevelLayoutData.ToUnity(VentTravelRule.LandingOffset(i));
            Vector3 center = origin + offset;
            float distance = offset.magnitude;

            // 벽 너머 자리로 옮기지 않는다.
            if (distance > MinDistance && IsPathBlocked(origin, offset / distance, distance, null))
            {
                continue;
            }

            // 지정한 서는 점과 높이가 크게 다른 바닥(상자 위·덕트 아래)은 도착 자리가 아니다.
            if (!TryFindFloor(center, bodyOffset.y + FloorSearch, out float floorY) || floorY > floorPoint.y + FloorSearch)
            {
                continue;
            }

            Vector3 candidate = new Vector3(center.x, floorY + PivotAboveFloor, center.z);

            if (!IsOccupied(candidate, inDuct))
            {
                pivot = candidate;
                return true;
            }
        }

        pivot = default;
        return false;
    }

    /// <summary>이동하는 사이 도착 자리에 누가 들어섰으면 둘레의 빈 자리로 바꾼다. 빈 자리가 없으면 원래 자리.</summary>
    public Vector3 ResolveArrival(Vector3 pivot, float yaw, bool inDuct)
    {
        return IsOccupied(pivot, inDuct) &&
               TryFindLanding(pivot + Vector3.down * PivotAboveFloor, yaw, inDuct, out Vector3 free)
            ? free
            : pivot;
    }

    public void SetPosition(Vector3 position)
    {
        // CharacterController 가 켜져 있으면 transform 직접 대입이 덮어써진다.
        _controller.enabled = false;
        _body.position = position;
        _controller.enabled = true;
    }

    private bool IsOccupied(Vector3 pivot, bool inDuct)
    {
        Vector3 center = pivot + Vector3.up * CenterHeight(inDuct);
        Vector3 offset = Vector3.up * Mathf.Max(0f, HalfHeight(inDuct) - Radius);
        int count = Physics.OverlapCapsuleNonAlloc(center + offset, center - offset, Radius * OccupancyRadius, _overlaps,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);

        for (int i = 0; i < count; i++)
        {
            if (!_overlaps[i].transform.IsChildOf(_body) &&
                !(inDuct && _overlaps[i].GetComponentInParent<EnemyAgent>() != null))
            {
                return true;
            }
        }

        return false;
    }

    private bool IsPathBlocked(Vector3 origin, Vector3 direction, float distance, Transform ignored)
    {
        int count = Physics.RaycastNonAlloc(origin, direction, _hits, distance,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);

        for (int i = 0; i < count; i++)
        {
            Collider hit = _hits[i].collider;

            if (!IsCreature(hit) && (ignored == null || !hit.transform.IsChildOf(ignored)))
            {
                return true;
            }
        }

        return false;
    }

    private bool TryFindFloor(Vector3 center, float maxDrop, out float floorY)
    {
        int count = Physics.RaycastNonAlloc(center, Vector3.down, _hits, maxDrop,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        float nearest = float.MaxValue;
        int found = -1;

        for (int i = 0; i < count; i++)
        {
            if (_hits[i].distance < nearest && !IsCreature(_hits[i].collider))
            {
                nearest = _hits[i].distance;
                found = i;
            }
        }

        floorY = found >= 0 ? _hits[found].point.y : 0f;
        return found >= 0 && _hits[found].normal.y >= MinFloorNormalY;
    }

    // 플레이어(나 포함)와 적. 움직이므로 벽·바닥으로 세지 않는다. 키를 누른 틱과 도착 틱에만 불린다.
    private static bool IsCreature(Collider collider)
    {
        return collider.GetComponentInParent<PlayerController>() != null ||
               collider.GetComponentInParent<EnemyAgent>() != null;
    }
}
