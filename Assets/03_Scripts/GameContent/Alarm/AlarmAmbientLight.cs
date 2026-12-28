using System.Collections.Generic;
using Pawntom.Stage;
using UnityEngine;

/// <summary>
/// 맵 경보가 주변 빛과 반사를 어둡고 붉게 바꾼다. 주변 빛은 맵 전체에 하나뿐이라 보는 이가 선 자리를 따른다.
/// </summary>
internal sealed class AlarmAmbientLight
{
    private const float BlendSeconds = 0.3f;
    private const float DarkShare = 0.4f; // 붉은 등이 켜지기 전 잠깐은 더 어둡다

    private struct Ambient
    {
        public Color Sky;
        public Color Equator;
        public Color Ground;

        public static Ambient Current
        {
            get
            {
                return new Ambient
                {
                    Sky = RenderSettings.ambientSkyColor,
                    Equator = RenderSettings.ambientEquatorColor,
                    Ground = RenderSettings.ambientGroundColor
                };
            }
        }

        public void Apply(Color tint)
        {
            RenderSettings.ambientSkyColor = Sky * tint;
            RenderSettings.ambientEquatorColor = Equator * tint;
            RenderSettings.ambientGroundColor = Ground * tint;
        }
    }

    private sealed class Probe
    {
        public ReflectionProbe Source;
        public float Intensity;
        public float Distance;
        public float Shown;
    }

    private readonly List<Probe> _probes = new List<Probe>(80);
    private Ambient _normal;
    private Ambient _shown;
    private Vector3 _origin;
    private Color _tint;
    private float _reflectionLevel;
    private float _share;

    public void TakeOver(Vector3 origin, Color tint, float reflectionLevel)
    {
        _origin = origin;
        _tint = tint;
        _reflectionLevel = reflectionLevel;
        _share = 0f;
        _normal = Ambient.Current;
        _probes.Clear();

        foreach (ReflectionProbe source in Object.FindObjectsByType<ReflectionProbe>(FindObjectsSortMode.None))
        {
            _probes.Add(new Probe
            {
                Source = source,
                Intensity = source.intensity,
                Distance = AlarmMoment.Distance(origin, source.transform.position),
                Shown = 1f
            });
        }
    }

    /// <param name="isSafe">보는 이가 본부 안에 있다. 본부는 경보 중에도 평소 그대로다.</param>
    public void Show(AlarmMoment moment, Vector3 eye, bool isSafe)
    {
        AlarmLight state = moment.At(AlarmMoment.Distance(_origin, eye));
        float target = isSafe ? 0f : 1f - state.Normal;
        _share = Mathf.MoveTowards(_share, target, Time.unscaledDeltaTime / BlendSeconds);
        _normal.Apply(Color.Lerp(Color.white, _tint * Mathf.Lerp(DarkShare, 1f, state.Red), _share));
    }

    /// <summary>
    /// 반사 프로브는 평소 조명으로 구운 것이라 그대로 두면 바닥이 하얗게 비친다.
    /// 경보의 물결이 다 지나간 뒤에는 부를 필요가 없다.
    /// </summary>
    public void ShowReflections(AlarmMoment moment)
    {
        for (int i = 0; i < _probes.Count; i++)
        {
            Probe probe = _probes[i];
            float share = Mathf.Lerp(_reflectionLevel, 1f, moment.At(probe.Distance).Normal);

            if (probe.Source != null && !Mathf.Approximately(share, probe.Shown))
            {
                probe.Shown = share;
                probe.Source.intensity = probe.Intensity * share;
            }
        }
    }

    /// <param name="isSceneStaying">씬이 내려가는 중이면 주변 빛은 이미 다음 씬의 것이라 건드리지 않는다.</param>
    public void GiveBack(bool isSceneStaying)
    {
        if (isSceneStaying)
        {
            _normal.Apply(Color.white);
        }

        foreach (Probe probe in _probes)
        {
            if (probe.Source != null)
            {
                probe.Source.intensity = probe.Intensity;
            }
        }
    }

    /// <summary>지도를 그리는 동안 평소 주변 빛으로 둔다.</summary>
    public void BeginMap()
    {
        _shown = Ambient.Current;
        _normal.Apply(Color.white);
    }

    public void EndMap()
    {
        _shown.Apply(Color.white);
    }
}
