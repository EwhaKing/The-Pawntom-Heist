using System.Collections.Generic;
using Pawntom.Stage;
using UnityEngine;

/// <summary>
/// 벽에 달린 경보등. 평소에는 꺼져 있다가 맵 경보(<see cref="MapAlarm"/>)가 울리면 붉은 유리 안에서 거울이 돌며
/// 방을 훑는다. 아래 나팔 자리에서 사이렌이 난다(<see cref="AlarmSirens"/>).
/// 스스로는 아무것도 판단하지 않고 <see cref="MapAlarm"/> 이 시키는 대로 보여 주기만 한다.
/// </summary>
[DisallowMultipleComponent]
[AddComponentMenu("Pawntom/Gameplay/Alarm Beacon")]
public sealed class AlarmBeacon : MonoBehaviour
{
    private const float HaloGap = 0.17f;     // 번짐이 유리 속에 묻히지 않게 보는 이 쪽으로 띄우는 거리(m)
    private const float HaloSize = 0.75f;
    private const float FlashSize = 0.85f;   // 빛줄기가 나를 비출 때 번짐이 더 커지는 정도
    private const float FlashSharpness = 26f;

    private static readonly List<AlarmBeacon> Active = new List<AlarmBeacon>(96);
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static MaterialPropertyBlock _block;

    [Header("도는 부분")]
    [Tooltip("거울과 빛줄기가 도는 축. 빛줄기는 이 축의 좌우(X)로 뻗는다")]
    [SerializeField] private Transform rotor;
    [SerializeField] private MeshRenderer bulb;
    [Tooltip("공기 중에 보이는 빛줄기")]
    [SerializeField] private MeshRenderer shafts;

    [Header("유리와 번짐")]
    [SerializeField] private MeshRenderer glass;
    [SerializeField] private MeshRenderer halo;

    [Header("빛")]
    [Tooltip("벽을 훑는 빛(Spot). 여기 적힌 세기가 가장 밝을 때의 세기다")]
    [SerializeField] private Light beam;
    [Tooltip("등 둘레의 벽을 물들이는 빛(Point)")]
    [SerializeField] private Light glow;

    [Header("켜졌을 때의 재질")]
    [SerializeField] private Material[] litGlass;
    [SerializeField] private Material[] litBulb;

    [Tooltip("사이렌이 나는 나팔 입구")]
    [SerializeField] private Transform horn;

    private Material[] _darkGlass;
    private Material[] _darkBulb;
    private Color _haloColor;
    private float _beamIntensity;
    private float _beamPitch;
    private float _glowIntensity;
    private float _offset;
    private bool _lit;
    private bool _lighting;
    private bool _ready;

    /// <summary>켜져 있는 모든 경보등.</summary>
    public static IReadOnlyList<AlarmBeacon> All
    {
        get { return Active; }
    }

    /// <summary>사이렌이 나는 자리.</summary>
    public Vector3 HornPosition
    {
        get { return horn != null ? horn.position : transform.position; }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Active.Clear();
        _block = null;
    }

    private void Awake()
    {
        Prepare();
    }

    private void OnEnable()
    {
        Active.Add(this);
    }

    private void OnDisable()
    {
        Active.Remove(this);
    }

    private void Prepare()
    {
        if (_ready)
        {
            return;
        }

        _ready = true;
        _darkGlass = glass.sharedMaterials;
        _darkBulb = bulb.sharedMaterials;
        _haloColor = halo.sharedMaterial.GetColor(BaseColorId);
        _beamIntensity = beam.intensity;
        _beamPitch = beam.transform.localEulerAngles.x;
        _glowIntensity = glow.intensity;

        // 같은 방의 등이 한 몸처럼 돌지 않게 자리마다 다른 각도에서 시작한다. 모든 피어에서 같은 값이 나온다.
        Vector3 at = transform.position;
        _offset = Mathf.Repeat(at.x * 37.7f + at.z * 91.3f, 360f);
        SetLit(false);
    }

    /// <summary>등을 켜거나 끈다.</summary>
    public void SetLit(bool lit)
    {
        Prepare();
        _lit = lit;
        glass.sharedMaterials = lit ? litGlass : _darkGlass;
        bulb.sharedMaterials = lit ? litBulb : _darkBulb;
        shafts.enabled = lit;
        halo.enabled = lit;

        if (!lit)
        {
            StopLighting();
        }
    }

    private void StopLighting()
    {
        _lighting = false;
        beam.enabled = false;
        glow.enabled = false;
    }

    /// <summary>한 프레임을 보여 준다.</summary>
    /// <param name="elapsed">경보가 울린 뒤 흐른 시간(초).</param>
    /// <param name="level">붉은 등의 밝기(0~1).</param>
    /// <param name="lightShare">방을 실제로 비추는 몫(0~1). 멀리 있는 등은 0 이라 유리와 번짐만 보인다.</param>
    /// <param name="shadows">이 등의 빛에 그림자를 드리운다(가장 가까운 등 하나만).</param>
    /// <param name="eye">보는 이의 자리.</param>
    public void Show(float elapsed, float level, float lightShare, bool shadows, Vector3 eye)
    {
        bool lit = level > 0f;

        if (lit != _lit)
        {
            SetLit(lit);
        }

        if (_lighting && lightShare <= 0f)
        {
            StopLighting();
        }

        if (!lit || (lightShare <= 0f && !glass.isVisible && !halo.isVisible))
        {
            return;
        }

        float angle = AlarmLightRule.BeaconAngle(elapsed, _offset);
        rotor.localRotation = Quaternion.Euler(0f, angle, 0f);
        ShowHalo(level, eye);

        if (lightShare > 0f)
        {
            _lighting = true;
            ShowBeam(angle, level * lightShare, shadows);
        }
    }

    private void ShowBeam(float angle, float strength, bool shadows)
    {
        float sweep = AlarmLightRule.Sweep(angle, out float yaw);
        bool on = strength * sweep > 0.004f;

        if (beam.enabled != on)
        {
            beam.enabled = on;
        }

        if (on)
        {
            LightShadows wanted = shadows ? LightShadows.Soft : LightShadows.None;

            if (beam.shadows != wanted)
            {
                beam.shadows = wanted;
            }

            beam.transform.localRotation = Quaternion.Euler(_beamPitch, yaw, 0f);
            beam.intensity = _beamIntensity * strength * sweep;
        }

        if (!glow.enabled)
        {
            glow.enabled = true;
        }

        glow.intensity = _glowIntensity * strength;
    }

    // 빛줄기가 보는 이를 스치는 순간 등이 번쩍인다.
    private void ShowHalo(float level, Vector3 eye)
    {
        Vector3 lamp = beam.transform.position;
        Vector3 toEye = eye - lamp;
        float distance = toEye.magnitude;

        if (distance < 0.05f)
        {
            return;
        }

        toEye /= distance;
        Vector3 flat = new Vector3(toEye.x, 0f, toEye.z).normalized;
        float facing = Mathf.Abs(Vector3.Dot(rotor.right, flat));
        float flash = Mathf.Pow(facing, FlashSharpness);

        Transform haloTransform = halo.transform;
        haloTransform.SetPositionAndRotation(lamp + toEye * HaloGap, Quaternion.LookRotation(toEye));
        haloTransform.localScale = Vector3.one * ((HaloSize + FlashSize * flash) * (1f + distance * 0.02f));

        _block ??= new MaterialPropertyBlock();
        _block.SetColor(BaseColorId, _haloColor * (level * (0.38f + 0.62f * flash)));
        halo.SetPropertyBlock(_block);
    }
}
