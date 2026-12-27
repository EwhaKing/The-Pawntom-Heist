using System;
using Pawntom.Enemy.Adapters;
using Pawntom.Stage;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 맵 경보의 모습(씬에 1개). 캣닢이 사라지면 그 자리에서부터 바깥쪽으로 조명이 꺼졌다가 붉은 비상등으로 바뀌고,
/// 방마다 달린 경보등(<see cref="AlarmBeacon"/>)이 돈다. 소리는 <see cref="WorldSfx"/> 가 이 상태를 보고 낸다.
/// <list type="bullet">
/// <item>화면에는 아무것도 덮지 않는다. 맵의 조명이 실제로 바뀌므로 전시품과 적도 그 빛을 받는다.</item>
/// <item>본부는 그대로다. 본부에 들어가면 주변 빛도 평소로 돌아온다. 미니맵과 본부 지도의 색도 바뀌지 않는다.</item>
/// <item>본편은 복제된 <see cref="CatnipAlarm"/> 을 지켜보다 스스로 켜지고, 튜토리얼은 <see cref="Begin"/> 을 부른다.
///       시간표(<see cref="AlarmLightRule"/>)가 흐른 시간만으로 정해지므로 모든 피어가 같은 그림을 본다.</item>
/// </list>
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(150)]
[AddComponentMenu("Pawntom/Gameplay/Map Alarm")]
public sealed class MapAlarm : MonoBehaviour
{
    private const float FadeOutSeconds = 1.4f;
    private const float SettledSeconds = 4f; // 이때면 물결이 맵 끝까지 지나가 모델과 반사는 더 바뀌지 않는다
    private const int MinimapLayers = (1 << 6) | (1 << 7) | (1 << 8);

    [Header("비상등이 되는 조명")]
    [Tooltip("이 아래의 실시간 조명이 붉어진다. 본부 조명은 넣지 않는다")]
    [SerializeField] private Transform[] lightRoots = Array.Empty<Transform>();
    [SerializeField] private Color lightColor = new Color(1f, 0.10f, 0.07f, 1f);
    [Tooltip("평소 세기에 곱한다")]
    [SerializeField, Range(0f, 1.5f)] private float lightLevel = 0.62f;
    [Tooltip("맵 전체를 옅게 채우는 방향광의 색. 등보다 옅은 붉은색이라 전시품의 원래 색이 조금 남는다")]
    [SerializeField] private Color fillColor = new Color(1f, 0.45f, 0.38f, 1f);
    [SerializeField, Range(0f, 5f)] private float fillLevel = 1.15f;

    [Header("빛나는 전등 모델")]
    [Tooltip("이 아래에서 아래 재질을 쓰는 모델이 함께 붉어진다")]
    [SerializeField] private Transform[] lampRoots = Array.Empty<Transform>();
    [SerializeField] private Material[] lampMaterials = Array.Empty<Material>();
    [SerializeField, ColorUsage(false, true)] private Color lampGlow = new Color(1.5f, 0.10f, 0.07f, 1f);

    [Header("주변 빛")]
    [Tooltip("평소 주변 빛에 곱한다")]
    [SerializeField] private Color ambientTint = new Color(0.31f, 0.145f, 0.135f, 1f);
    [Tooltip("반사 프로브의 세기에 곱한다")]
    [SerializeField, Range(0f, 1f)] private float reflectionLevel = 0.35f;

    [Header("구운 조명 (라이트맵을 쓰는 맵만)")]
    [SerializeField] private Transform[] bakedRoots = Array.Empty<Transform>();
    [Tooltip("라이트맵에 그대로 곱하는 값(선형)")]
    [SerializeField] private Color bakedTint = new Color(0.32f, 0.055f, 0.045f, 1f);
    [SerializeField] private Shader bakedTintShader;

    [Header("경보등")]
    [Tooltip("실제로 방을 비추는 가까운 경보등의 수. 나머지는 유리만 돈다")]
    [SerializeField, Range(1, 16)] private int lightingBeacons = 8;
    [SerializeField, Min(5f)] private float beaconReach = 26f;

    private readonly AlarmHouseLights _houseLights = new AlarmHouseLights();
    private readonly AlarmLampModels _lamps = new AlarmLampModels();
    private readonly AlarmAmbientLight _ambient = new AlarmAmbientLight();
    private readonly AlarmBakedLight _baked = new AlarmBakedLight();
    private readonly AlarmBeaconField _beacons = new AlarmBeaconField();

    private Vector3 _origin;
    private float _startedAt;
    private float _endedAt;
    private bool _isShowing;
    private bool _isSettled;
    private bool _isDrawingMap;

    /// <summary>지금 울리고 있는 경보. 없으면 null.</summary>
    public static MapAlarm Current { get; private set; }

    /// <summary>경보의 물결이 닿아 조명 하나가 막 꺼졌다(조명의 자리).</summary>
    public static event Action<Vector3> LightWentOut;

    /// <summary>경보가 울리고 있는가. 잦아드는 동안은 아니다.</summary>
    public bool IsRunning { get; private set; }

    /// <summary>경보가 울린 뒤 흐른 시간(초).</summary>
    public float Elapsed
    {
        get { return Time.unscaledTime - _startedAt; }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Current = null;
        LightWentOut = null;
    }

    // ───────── 켜고 끄기 ─────────

    /// <summary>경보를 울린다. 이미 울리고 있으면 아무 일도 하지 않는다.</summary>
    /// <param name="origin">경보가 시작된 자리. 여기서부터 조명이 꺼져 나간다.</param>
    /// <param name="elapsedSeconds">이미 울리던 경보에 늦게 들어왔으면 그동안 흐른 시간.</param>
    public void Begin(Vector3 origin, float elapsedSeconds = 0f)
    {
        if (IsRunning)
        {
            return;
        }

        GiveBack();
        _origin = origin;
        _startedAt = Time.unscaledTime - Mathf.Max(0f, elapsedSeconds);
        IsRunning = true;
        Current = this;
        TakeOver();
    }

    /// <summary>경보를 끝낸다. 붉은 등이 잦아들고 평소 조명이 돌아온다.</summary>
    public void End()
    {
        if (!IsRunning)
        {
            return;
        }

        IsRunning = false;
        _endedAt = Time.unscaledTime;

        if (Current == this)
        {
            Current = null;
        }
    }

    /// <summary>잦아드는 모습 없이 바로 평소로 되돌린다.</summary>
    public void EndNow()
    {
        End();
        GiveBack();
    }

    private void Awake()
    {
        _lamps.Find(lampRoots, lampMaterials);
    }

    private void OnEnable()
    {
        RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;
        RenderPipelineManager.endCameraRendering += OnEndCameraRendering;
    }

    private void OnDisable()
    {
        RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
        RenderPipelineManager.endCameraRendering -= OnEndCameraRendering;
        EndNow();
    }

    // 튜토리얼에는 CatnipAlarm 이 없다. 그때는 Begin/End 를 부르는 쪽이 정한다.
    private void FollowCatnipAlarm()
    {
        CatnipAlarm alarm = CatnipAlarm.Current;

        if (alarm == null)
        {
            return;
        }

        if (CatnipAlarm.IsActive)
        {
            Begin(alarm.Origin, alarm.ElapsedSeconds);
        }
        else
        {
            End();
        }
    }

    // ───────── 빌리고 돌려주기 ─────────

    private void TakeOver()
    {
        _isShowing = true;
        _isSettled = false;
        _houseLights.TakeOver(lightRoots, _origin, lightColor, lightLevel, fillColor, fillLevel);
        _lamps.TakeOver(_origin, lampGlow);
        _ambient.TakeOver(_origin, ambientTint, reflectionLevel);
        _baked.TakeOver(bakedRoots, _origin, bakedTint, bakedTintShader);
    }

    private void GiveBack()
    {
        if (!_isShowing)
        {
            return;
        }

        _isShowing = false;
        bool isSceneStaying = gameObject.scene.isLoaded;
        _houseLights.GiveBack();
        _lamps.GiveBack();
        _ambient.GiveBack(isSceneStaying);
        _baked.GiveBack(isSceneStaying);
        _beacons.GiveBack();
    }

    // ───────── 매 프레임 ─────────

    private void LateUpdate()
    {
        FollowCatnipAlarm();

        if (!_isShowing)
        {
            return;
        }

        float ending = IsRunning ? 0f : (Time.unscaledTime - _endedAt) / FadeOutSeconds;

        if (ending >= 1f)
        {
            GiveBack();
            return;
        }

        AlarmMoment moment = new AlarmMoment(Elapsed, ending);
        Vector3 eye = Eye();
        _houseLights.Show(moment, LightWentOut);
        _lamps.Pulse(moment);

        if (!_isSettled || moment.IsEnding)
        {
            _lamps.Show(moment);
            _ambient.ShowReflections(moment);
            _baked.Show(moment);
            _isSettled = moment.Elapsed > SettledSeconds;
        }

        _ambient.Show(moment, eye, EnemySafeZone.Registry.Contains(eye));
        _beacons.Show(moment, _origin, eye, lightingBeacons, beaconReach);
    }

    private Vector3 Eye()
    {
        Camera view = Camera.main;
        return view != null ? view.transform.position : _origin;
    }

    // ───────── 지도 ─────────

    // 미니맵과 본부 지도는 경보 중에도 평소 색이어야 한다. 그리는 동안만 맵 전체에 걸리는 빛을 평소 값으로 둔다.
    private void OnBeginCameraRendering(ScriptableRenderContext context, Camera view)
    {
        if (!_isShowing || view.targetTexture == null || view.cullingMask == 0 || (view.cullingMask & ~MinimapLayers) != 0)
        {
            return;
        }

        _isDrawingMap = true;
        _houseLights.BeginMap();
        _ambient.BeginMap();
    }

    private void OnEndCameraRendering(ScriptableRenderContext context, Camera view)
    {
        if (!_isDrawingMap)
        {
            return;
        }

        _isDrawingMap = false;
        _houseLights.EndMap();
        _ambient.EndMap();
    }
}
