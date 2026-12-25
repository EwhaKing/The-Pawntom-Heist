using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// LightControlButtonUI
///
/// 담당:
/// - CCTV 전등 탭의 전등 버튼 관리
/// - 구역이 발견되기 전에는 버튼 숨김
/// - 클릭 시 해킹 미니게임 실행
/// - 해킹 성공 시 전등 해금 + 소등을 요청(5초 뒤 자동 점등). 꺼져 있는 동안 지도에 어두운 구역 표시
/// - 한 번 쓰면(해금되면) 스테이지가 끝날 때까지 다시 쓸 수 없다 — 회색으로 표시하고 클릭을 무시한다
/// - 본부 지도에 방마다 자동으로 만들어질 때는 <see cref="Setup"/> 으로 대상을 받는다(TerminalRoomDeviceLayer)
///
/// 네트워크:
/// - 조작은 모두 상태 권한(호스트)에 보내는 요청이다. 아이콘 색은 동기화된 전등 상태만 보고 칠한다 —
///   결과가 오기 전에 성공으로 칠하지 않는다. 결과를 기다리는 동안(<see cref="PendingSeconds"/>) 다시 해킹하지 않는다.
///
/// 사용 위치:
/// - MainbaseControlUI > MapContent > Page_Light > LightButton_01에 붙임
/// </summary>
public class LightControlButtonUI : MonoBehaviour, IPointerClickHandler
{
    [Header("Target")]
    [SerializeField] private ControllableLight targetLight;

    [Header("Discovery")]
    [SerializeField] private DiscoverableArea targetArea;

    [Header("UI")]
    [SerializeField] private Image iconImage;
    [SerializeField] private CanvasGroup canvasGroup;

    [Tooltip("전등이 꺼졌을 때 CCTV 지도 위에 표시할 어두운 구역 UI입니다. 없어도 됩니다.")]
    [SerializeField] private GameObject darkAreaOverlay;

    [Header("Hacking")]
    [SerializeField] private Hacking.HackingManager hackingManager;
    [SerializeField] private Hacking.SecurityLevel hackingLevel = Hacking.SecurityLevel.Normal;

    [Header("Colors")]
    [Tooltip("아직 쓰지 않은 전등")]
    [SerializeField] private Color lockedColor = new Color(1f, 0.85f, 0.1f, 1f);
    [Tooltip("지금 꺼져 있는 동안(5초)")]
    [SerializeField] private Color lightOffColor = new Color(0.35f, 0.35f, 0.35f, 1f);
    [SerializeField] private Color hackingColor = new Color(0.75f, 0.45f, 1f, 1f);
    [Tooltip("이미 쓴 전등(다시 켜진 뒤) — 재사용 불가")]
    [SerializeField] private Color usedColor = new Color(0.5f, 0.5f, 0.5f, 0.85f);

    private bool isHacking;

    // 해킹 성공 요청을 보낸 뒤 해금 상태가 돌아오기를 기다리는 동안. 그사이 클릭으로 해킹을 또 열지 않는다.
    private const float PendingSeconds = 1.5f;
    private float _unlockPendingUntil;

    private bool IsUnlockPending => !targetLight.IsUnlocked && Time.unscaledTime < _unlockPendingUntil;

    /// <summary>코드로 버튼을 만들 때 대상을 넣는다(TerminalRoomDeviceLayer). 구역은 전등에 연결된 구역을 쓴다.</summary>
    public void Setup(ControllableLight light, Image icon, GameObject overlay)
    {
        targetLight = light;
        targetArea = light != null ? light.Area : null;
        iconImage = icon;
        darkAreaOverlay = overlay;
        RefreshUI();
    }

    /// <summary>이 버튼이 조작하는 전등.</summary>
    public ControllableLight TargetLight => targetLight;

    // 구역이 비어 있으면 전등에 연결된 구역으로, 그것도 없으면 늘 열린 것으로 본다.
    private bool IsAreaOpen
    {
        get
        {
            DiscoverableArea area = targetArea != null ? targetArea : (targetLight != null ? targetLight.Area : null);
            if (area != null && !area.IsDiscovered)
            {
                return false;
            }

            // 지도 가림막(MapHiddenSpace)으로 가려진 방이면 조작 불가.
            if (targetLight != null)
            {
                Vector3 point = targetLight.Shape != null ? targetLight.Shape.Anchor : targetLight.transform.position;

                if (MapHiddenSpace.IsHiddenAt(point))
                {
                    return false;
                }
            }

            return true;
        }
    }

    private void Awake()
    {
        if (iconImage == null)
        {
            iconImage = GetComponent<Image>();
        }

        if (canvasGroup == null)
        {
            canvasGroup = GetComponent<CanvasGroup>();
        }

        if (hackingManager == null)
        {
            hackingManager = FindFirstObjectByType<Hacking.HackingManager>();
        }

        RefreshUI();
    }

    private void Update()
    {
        RefreshUI();
    }

    /// <summary>
    /// 전등 버튼 클릭 처리
    /// </summary>
    public void OnPointerClick(PointerEventData eventData)
    {
        if (targetLight == null)
        {
            Debug.LogWarning("[LightControlButtonUI] Target Light가 연결되지 않았습니다.");
            return;
        }

        if (!IsAreaOpen)
        {
            Debug.Log("[LightControlButtonUI] 아직 발견되지 않은 구역입니다.");
            return;
        }

        if (targetLight.IsUsed)
        {
            Debug.Log("[LightControlButtonUI] 이미 사용한 전등입니다(스테이지당 1회).");
            return;
        }

        if (isHacking)
        {
            Debug.Log("[LightControlButtonUI] 이미 해킹 진행 중입니다.");
            return;
        }

        if (IsUnlockPending)
        {
            Debug.Log("[LightControlButtonUI] 해금 결과를 기다리는 중입니다.");
            return;
        }

        StartHacking();
    }

    /// <summary>
    /// 전등 해킹 미니게임 시작
    /// </summary>
    private void StartHacking()
    {
        if (hackingManager == null)
        {
            hackingManager = FindFirstObjectByType<Hacking.HackingManager>();
        }

        if (hackingManager == null)
        {
            Debug.LogWarning("[LightControlButtonUI] HackingManager를 찾지 못했습니다.");
            return;
        }

        Debug.Log("[LightControlButtonUI] 전등 해킹 시작");

        // 팝업이 뜨지 않으면(이미 다른 해킹 중·사망 등) 결과 콜백이 오지 않는다. 그때 "해킹 중"을 세우면 버튼이 영영 잠긴다.
        isHacking = hackingManager.TryOpenHackingPopup(hackingLevel, OnHackingFinished);
    }

    /// <summary>
    /// 해킹 미니게임 결과 처리
    /// </summary>
    private void OnHackingFinished(bool isSuccess)
    {
        isHacking = false;

        if (targetLight == null)
        {
            return;
        }

        if (isSuccess)
        {
            Debug.Log("[LightControlButtonUI] 해킹 성공. 전등 해금 + 소등 요청");

            // 해금과 소등을 한 요청으로 보낸다(두 요청으로 나누면 클라이언트에서는 해금이 반영되기 전이라 토글이 막힌다).
            _unlockPendingUntil = Time.unscaledTime + PendingSeconds;
            targetLight.UnlockAndTurnOff();
        }
        else
        {
            Debug.Log("[LightControlButtonUI] 해킹 실패. 전등 상태 유지");
        }

        RefreshUI();
    }

    /// <summary>
    /// 전등 상태에 따라 CCTV 버튼 UI를 갱신합니다.
    /// </summary>
    private void RefreshUI()
    {
        if (targetLight == null)
        {
            SetVisible(false);

            if (darkAreaOverlay != null)
            {
                darkAreaOverlay.SetActive(false);
            }

            return;
        }

        if (!IsAreaOpen)
        {
            SetVisible(false);

            if (darkAreaOverlay != null)
            {
                darkAreaOverlay.SetActive(false);
            }

            return;
        }

        SetVisible(true);

        if (iconImage != null)
        {
            if (isHacking || IsUnlockPending)
            {
                iconImage.color = hackingColor;
            }
            else if (!targetLight.IsUsed)
            {
                iconImage.color = lockedColor;
            }
            else
            {
                // 꺼져 있는 5초 동안은 소등 색, 다시 켜진 뒤에는 회색(재사용 불가).
                iconImage.color = targetLight.IsOn ? usedColor : lightOffColor;
            }
        }

        if (darkAreaOverlay != null)
        {
            darkAreaOverlay.SetActive(targetLight.IsUnlocked && !targetLight.IsOn);
        }
    }

    /// <summary>
    /// 버튼 표시/클릭 가능 상태 변경
    /// </summary>
    private void SetVisible(bool isVisible)
    {
        if (canvasGroup != null)
        {
            canvasGroup.alpha = isVisible ? 1f : 0f;
            canvasGroup.interactable = isVisible;
            canvasGroup.blocksRaycasts = isVisible;
        }
        else if (iconImage != null)
        {
            Color color = iconImage.color;
            color.a = isVisible ? 1f : 0f;
            iconImage.color = color;
            iconImage.raycastTarget = isVisible;
        }
    }
}