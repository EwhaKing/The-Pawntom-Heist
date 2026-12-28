using Pawntom.Stage;
using UnityEngine;

/// <summary>
/// 맵 경보의 한 순간. "경보가 시작된 자리에서 이만큼 떨어진 곳은 지금 얼마나 어둡고 붉은가"를 답한다.
/// 시간표는 <see cref="AlarmLightRule"/> 이 정한다.
/// </summary>
internal readonly struct AlarmMoment
{
    private readonly float _ending;

    /// <param name="elapsed">경보가 울린 뒤 흐른 시간(초).</param>
    /// <param name="ending">경보가 잦아든 정도(0~1). 울리는 동안에는 0.</param>
    public AlarmMoment(float elapsed, float ending)
    {
        Elapsed = elapsed;
        _ending = ending;
    }

    /// <summary>경보가 울린 뒤 흐른 시간(초).</summary>
    public float Elapsed { get; }

    /// <summary>경보가 잦아드는 중인가.</summary>
    public bool IsEnding
    {
        get { return _ending > 0f; }
    }

    /// <summary>경보가 시작된 자리에서 <paramref name="distance"/> 떨어진 조명의 상태.</summary>
    public AlarmLight At(float distance)
    {
        return AlarmLightRule.Ending(AlarmLightRule.At(Elapsed, distance), _ending);
    }

    /// <summary>모든 붉은 등이 함께 나눠 쓰는 밝기(0~1).</summary>
    public float SharedGlow
    {
        get { return AlarmLightRule.Ending(new AlarmLight(0f, AlarmLightRule.Pulse(Elapsed)), _ending).Red; }
    }

    /// <summary>경보가 시작된 자리까지의 수평 거리.</summary>
    public static float Distance(Vector3 origin, Vector3 point)
    {
        point.y = origin.y;
        return Vector3.Distance(point, origin);
    }
}
