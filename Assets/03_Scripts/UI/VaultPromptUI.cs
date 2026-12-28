using Fusion;
using UnityEngine;
using TMPro;

/// <summary>
/// VaultPromptUI
///
/// 담당:
/// - 로컬 플레이어와 금고 사이의 거리 검사
/// - 현재 선택한 인벤토리 아이템 검사
/// - 금고 상태에 따른 안내 문구 실시간 표시
///
/// 사용 위치:
/// - Canvas_HUD > VaultPromptUI
///
/// 주의:
/// - VaultPromptUI 오브젝트는 Active ON 유지
/// - 금고가 열리면 문구를 자동으로 숨깁니다.
/// </summary>
public class VaultPromptUI : MonoBehaviour
{
    [Header("UI")]
    [SerializeField] private TextMeshProUGUI promptText;

    [Header("Vault")]
    [Tooltip("TutorialVault_Main의 VaultChest를 연결합니다.")]
    [SerializeField] private VaultChest targetVault;

    private PlayerInteraction localPlayer;
    private VaultKeyInventoryBridge keyBridge;

    // 금고나 내 플레이어가 아직 없을 때 씬 전체를 훑는 간격(초). 매 프레임 찾으면 할당이 계속 생긴다.
    private const float SearchIntervalSeconds = 0.5f;
    private float nextSearchTime;

    // 지금 떠 있는 문구가 어떤 상태로 만들어졌는지. 상태가 그대로면 문구를 새로 조립하지 않는다.
    private bool isPromptShown;
    private int shownKeyCount;
    private bool shownHasKey;

    private void Awake()
    {
        if (promptText != null)
            promptText.text = "";
    }

    private void Update()
    {
        if (promptText == null)
            return;

        if ((targetVault == null || localPlayer == null) && Time.unscaledTime >= nextSearchTime)
        {
            nextSearchTime = Time.unscaledTime + SearchIntervalSeconds;

            // 씬에서 금고 찾기
            if (targetVault == null)
            {
                targetVault = FindFirstObjectByType<VaultChest>();
            }

            // 로컬 플레이어 찾기
            if (localPlayer == null)
            {
                FindLocalPlayer();
            }
        }

        if (targetVault == null || localPlayer == null)
        {
            HidePrompt();
            return;
        }

        // UI 또는 해킹 팝업이 열려 있다면 안내 숨김
        if (GameplayInputBlocker.IsBlocked ||
            Hacking.HackingManager.AnyHackingActive)
        {
            HidePrompt();
            return;
        }

        // 금고가 아직 Fusion에서 Spawn되지 않았다면 숨김
        if (targetVault.Object == null ||
            !targetVault.Object.IsValid)
        {
            HidePrompt();
            return;
        }

        // 이미 금고를 열었다면 안내 숨김
        if (targetVault.IsOpened)
        {
            HidePrompt();
            return;
        }

        // 금고 앞 상호작용 범위 밖이면 안내 숨김(E 입력과 같은 기준)
        if (!targetVault.IsPlayerInRange(localPlayer.transform.position))
        {
            HidePrompt();
            return;
        }

        // 현재 선택된 인벤토리 슬롯에 열쇠가 있는지 확인
        bool hasSelectedKey =
            keyBridge != null && keyBridge.HasSelectedKey;

        // 금고 상태에 맞는 안내 문구 출력(넣은 열쇠 수나 손에 든 것이 바뀌었을 때만)
        int usedKeyCount = targetVault.UsedKeyCount;

        if (isPromptShown &&
            usedKeyCount == shownKeyCount &&
            hasSelectedKey == shownHasKey)
            return;

        isPromptShown = true;
        shownKeyCount = usedKeyCount;
        shownHasKey = hasSelectedKey;
        promptText.text =
            targetVault.GetPrompt(hasSelectedKey);
    }

    /// <summary>
    /// 현재 로컬 플레이어와
    /// 해당 플레이어의 금고 열쇠 관리 스크립트를 찾습니다.
    /// </summary>
    private void FindLocalPlayer()
    {
        PlayerInteraction[] players =
            FindObjectsByType<PlayerInteraction>(
                FindObjectsSortMode.None
            );

        foreach (PlayerInteraction player in players)
        {
            if (player.Object == null ||
                !player.Object.IsValid)
                continue;

            if (!player.Object.HasInputAuthority)
                continue;

            localPlayer = player;

            keyBridge =
                player.GetComponent<VaultKeyInventoryBridge>();

            if (keyBridge == null)
            {
                Debug.LogWarning(
                    "[VaultPromptUI] VaultKeyInventoryBridge가 없습니다."
                );
            }

            Debug.Log(
                "[VaultPromptUI] 로컬 플레이어 연결 성공"
            );

            return;
        }
    }

    /// <summary>
    /// 금고 안내 문구 숨김.
    /// </summary>
    private void HidePrompt()
    {
        if (!isPromptShown)
            return;

        isPromptShown = false;
        promptText.text = "";
    }
}
