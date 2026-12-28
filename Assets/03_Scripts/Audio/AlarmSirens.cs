using System.Collections.Generic;
using Pawntom.Stage;
using UnityEngine;

/// <summary>
/// 맵 경보의 사이렌. 벽에 달린 경보등(<see cref="AlarmBeacon"/>)의 나팔에서 난다. 귀에 가까운 몇 대만 울리고,
/// 걸어가면 다음 나팔로 옮겨 간다. 모든 나팔이 같은 박자로 울려 붉은 등이 숨 쉬는 때와 맞는다.
/// 나팔이 없는 맵에서는 귓가에서 한 대가 울린다.
/// </summary>
internal sealed class AlarmSirens
{
    private const int Voices = 3;
    private const float PickSeconds = 0.25f;
    private const float StayMeters = 2.5f; // 두 나팔의 한가운데에서 소리가 왔다 갔다 하지 않게, 울리던 쪽을 이만큼 더 가깝게 친다
    private const float FadeInSeconds = 0.25f;
    private const float FadeOutSeconds = 0.7f;

    private readonly AlarmBeacon[] _horns = new AlarmBeacon[Voices];
    private readonly SfxLoop[] _loops = new SfxLoop[Voices];
    private readonly AlarmBeacon[] _nearest = new AlarmBeacon[Voices];
    private readonly float[] _distances = new float[Voices];
    private float _nextPick;

    /// <summary>한 프레임. <paramref name="level"/> 은 사이렌 전체의 크기(0~1).</summary>
    public void Tick(Vector3 ear, float elapsed, float level)
    {
        if (elapsed < AlarmLightRule.SirenDelaySeconds)
        {
            return;
        }

        float since = elapsed - AlarmLightRule.SirenDelaySeconds;

        if (AlarmBeacon.All.Count == 0)
        {
            Sound(0, null, ear, since);
            _loops[0].MoveTo(ear);
        }
        else if (Time.unscaledTime >= _nextPick)
        {
            _nextPick = Time.unscaledTime + PickSeconds;
            FindNearest(AlarmBeacon.All, ear);
            Assign(since);
        }

        for (int i = 0; i < Voices; i++)
        {
            _loops[i].SetLevel(level);
        }
    }

    public void Stop(float fadeSeconds)
    {
        for (int i = 0; i < Voices; i++)
        {
            Silence(i, fadeSeconds);
        }

        _nextPick = 0f;
    }

    private void FindNearest(IReadOnlyList<AlarmBeacon> beacons, Vector3 ear)
    {
        for (int i = 0; i < Voices; i++)
        {
            _nearest[i] = null;
            _distances[i] = float.MaxValue;
        }

        for (int i = 0; i < beacons.Count; i++)
        {
            AlarmBeacon beacon = beacons[i];
            float distance = Vector3.Distance(beacon.HornPosition, ear);

            if (System.Array.IndexOf(_horns, beacon) >= 0)
            {
                distance -= StayMeters;
            }

            for (int k = 0; k < Voices; k++)
            {
                if (distance >= _distances[k])
                {
                    continue;
                }

                for (int m = Voices - 1; m > k; m--)
                {
                    _distances[m] = _distances[m - 1];
                    _nearest[m] = _nearest[m - 1];
                }

                _distances[k] = distance;
                _nearest[k] = beacon;
                break;
            }
        }
    }

    // 계속 울릴 나팔은 그대로 두고, 멀어진 자리에만 새로 가까워진 나팔을 넣는다.
    private void Assign(float since)
    {
        for (int i = 0; i < Voices; i++)
        {
            if (_horns[i] != null && System.Array.IndexOf(_nearest, _horns[i]) < 0)
            {
                Silence(i, FadeOutSeconds);
            }
        }

        for (int k = 0; k < Voices; k++)
        {
            AlarmBeacon beacon = _nearest[k];

            if (beacon == null || System.Array.IndexOf(_horns, beacon) >= 0)
            {
                continue;
            }

            for (int i = 0; i < Voices; i++)
            {
                if (_horns[i] == null)
                {
                    Sound(i, beacon, beacon.HornPosition, since);
                    break;
                }
            }
        }
    }

    private void Sound(int index, AlarmBeacon horn, Vector3 position, float since)
    {
        if (_loops[index].IsPlaying)
        {
            return;
        }

        _horns[index] = horn;
        _loops[index] = GameSfx.Loop(SfxId.AlarmLoop, position, 0f, FadeInSeconds, since);
    }

    private void Silence(int index, float fadeSeconds)
    {
        _loops[index].Stop(fadeSeconds);
        _loops[index] = default;
        _horns[index] = null;
    }
}
