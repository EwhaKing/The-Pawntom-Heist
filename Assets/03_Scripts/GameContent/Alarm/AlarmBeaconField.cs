using System.Collections.Generic;
using Pawntom.Stage;
using UnityEngine;

/// <summary>
/// 맵에 달린 경보등 전체를 돌린다. 방을 실제로 비추는 것은 보는 이에게 가까운 몇 개뿐이고, 나머지는 유리만 돈다.
/// 그림자는 가장 가까운 등 하나만 드리운다.
/// </summary>
internal sealed class AlarmBeaconField
{
    private const float FadeFrom = 0.7f;          // 닿는 거리의 이 지점부터 서서히 어두워져, 등이 바뀌는 순간이 튀지 않는다
    private const float ShadowSwitchRatio = 0.8f; // 그림자를 드리우는 등은 다른 등이 이만큼 더 가까워져야 바뀐다

    private readonly List<float> _distances = new List<float>(96);
    private AlarmBeacon _shadowBeacon;

    /// <param name="lightingCount">방을 실제로 비추는 등의 수.</param>
    /// <param name="maxReach">이보다 먼 등은 방을 비추지 않는다(m).</param>
    public void Show(AlarmMoment moment, Vector3 origin, Vector3 eye, int lightingCount, float maxReach)
    {
        IReadOnlyList<AlarmBeacon> beacons = AlarmBeacon.All;
        _distances.Clear();

        for (int i = 0; i < beacons.Count; i++)
        {
            _distances.Add(Vector3.Distance(beacons[i].transform.position, eye));
        }

        float reach = Mathf.Min(maxReach, DistanceOfRank(lightingCount));
        PickShadowBeacon(beacons, reach);

        for (int i = 0; i < beacons.Count; i++)
        {
            AlarmBeacon beacon = beacons[i];
            float level = moment.At(AlarmMoment.Distance(origin, beacon.transform.position)).Red;
            float share = 1f - AlarmLightRule.Smooth((_distances[i] / reach - FadeFrom) / (1f - FadeFrom));
            beacon.Show(moment.Elapsed, level, share, beacon == _shadowBeacon, eye);
        }
    }

    public void GiveBack()
    {
        IReadOnlyList<AlarmBeacon> beacons = AlarmBeacon.All;

        for (int i = 0; i < beacons.Count; i++)
        {
            beacons[i].SetLit(false);
        }

        _shadowBeacon = null;
    }

    // 가까운 순서로 rank 번째 다음에 오는 경보등까지의 거리. 등이 그보다 적으면 제한이 없다.
    private float DistanceOfRank(int rank)
    {
        if (_distances.Count <= rank)
        {
            return float.MaxValue;
        }

        float at = -1f;

        for (int found = 0; found <= rank; found++)
        {
            float next = float.MaxValue;

            for (int i = 0; i < _distances.Count; i++)
            {
                if (_distances[i] > at && _distances[i] < next)
                {
                    next = _distances[i];
                }
            }

            at = next;
        }

        return at;
    }

    private void PickShadowBeacon(IReadOnlyList<AlarmBeacon> beacons, float reach)
    {
        AlarmBeacon nearest = null;
        float best = reach;
        float current = float.MaxValue;

        for (int i = 0; i < beacons.Count; i++)
        {
            if (_distances[i] < best)
            {
                best = _distances[i];
                nearest = beacons[i];
            }

            if (beacons[i] == _shadowBeacon)
            {
                current = _distances[i];
            }
        }

        if (_shadowBeacon == null || best < current * ShadowSwitchRatio)
        {
            _shadowBeacon = nearest;
        }
    }
}
