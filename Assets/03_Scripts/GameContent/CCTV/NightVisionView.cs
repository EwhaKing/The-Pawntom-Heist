using Pawntom.Enemy.Adapters;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 고양이 야간 투시(GAME_DESIGN §1·§3.1 공통 패시브). 내 카메라가 불 꺼진 구역(<see cref="EnemyDarkness"/>) 안에 들어가면
/// 카메라에 붙은 약한 초록빛 조명과 옅은 초록 화면 막을 서서히 켜서, 완전히 깜깜하지 않고 야간투시경을 낀 듯 보이게 한다.
/// <para>
/// <b>내 화면에만</b> 적용된다(네트워크와 무관, 이 피어에서만 만든 오브젝트). 처음 어두운 구역이 생길 때
/// <see cref="EnsureExists"/> 로 씬에 하나 만들어진다. 색·세기는 위쪽 상수에서 바꾼다.
/// </para>
/// </summary>
public sealed class NightVisionView : MonoBehaviour
{
    private static readonly Color LightColor = new Color(0.6f, 1f, 0.65f, 1f);
    private static readonly Color TintColor = new Color(0.35f, 1f, 0.45f, 1f);

    private const float LightIntensity = 1.4f;   // 카메라 조명 최대 세기
    private const float LightRange = 16f;        // 카메라 조명이 닿는 거리(m)
    private const float TintAlpha = 0.14f;       // 화면 초록 막 최대 진하기
    private const float FadeSeconds = 0.6f;      // 켜지고 꺼지는 데 걸리는 시간

    private static NightVisionView _instance;

    private Light _light;
    private Image _tint;
    private float _blend;

    /// <summary>없으면 현재 씬에 하나 만든다(전등이 처음 꺼질 때 부른다).</summary>
    public static void EnsureExists()
    {
        if (_instance != null)
        {
            return;
        }

        GameObject host = new GameObject("NightVisionView");
        _instance = host.AddComponent<NightVisionView>();
    }

    private void Awake()
    {
        _instance = this;

        // 카메라를 따라다닐 조명. 그림자 없이 가까운 곳만 은은하게 밝힌다.
        GameObject lightObject = new GameObject("NightVisionLight");
        lightObject.transform.SetParent(transform, false);
        _light = lightObject.AddComponent<Light>();
        _light.type = LightType.Point;
        _light.color = LightColor;
        _light.range = LightRange;
        _light.intensity = 0f;
        _light.shadows = LightShadows.None;
        _light.enabled = false;

        // 화면 전체를 덮는 옅은 초록 막(HUD 보다 아래).
        GameObject canvasObject = new GameObject("NightVisionTint", typeof(Canvas));
        canvasObject.transform.SetParent(transform, false);
        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = -50;

        GameObject imageObject = new GameObject("Tint", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        imageObject.transform.SetParent(canvasObject.transform, false);
        RectTransform rect = (RectTransform)imageObject.transform;
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;

        _tint = imageObject.GetComponent<Image>();
        _tint.raycastTarget = false;
        _tint.color = new Color(TintColor.r, TintColor.g, TintColor.b, 0f);
        _tint.enabled = false;
    }

    private void OnDestroy()
    {
        if (_instance == this)
        {
            _instance = null;
        }
    }

    private void LateUpdate()
    {
        Camera view = Camera.main;
        bool inDark = view != null && EnemyDarkness.IsDark(view.transform.position);

        _blend = Mathf.MoveTowards(_blend, inDark ? 1f : 0f, Time.unscaledDeltaTime / FadeSeconds);
        bool visible = _blend > 0f;

        if (view != null)
        {
            _light.transform.position = view.transform.position;
        }

        _light.enabled = visible;
        _light.intensity = LightIntensity * _blend;

        _tint.enabled = visible;
        _tint.color = new Color(TintColor.r, TintColor.g, TintColor.b, TintAlpha * _blend);
    }
}