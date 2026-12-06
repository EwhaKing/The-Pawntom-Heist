using System.Collections.Generic;
using UnityEngine;

namespace Hacking
{
    /// <summary>
    /// HackingManager
    ///
    /// 담당:
    /// - 해킹 미니게임 팝업 생성
    /// - 보안 등급에 맞는 미니게임 프리팹 랜덤 선택
    /// - 미니게임 성공/실패 결과 처리
    /// - 외부 시스템이 해킹 결과를 받을 수 있도록 콜백 전달
    ///
    /// 사용 위치:
    /// - 씬에 있는 HackingManager 빈 오브젝트에 붙임
    /// </summary>
    public class HackingManager : MonoBehaviour
    {
        [Header("팝업 설정")]
        [SerializeField] private GameObject popupViewPrefab;
        [SerializeField] private Transform canvasParent;

        [Header("미니게임 풀")]
        [SerializeField] private List<HackingGameData> hackingGamePool = new List<HackingGameData>();

        [Header("[TEST ONLY] 테스트 전용 설정")]
        [Tooltip("에디터·개발 빌드에서만 동작한다. 정식 빌드에서 H 키로 아무 데서나 해킹 팝업이 뜨지 않게 한다.")]
        [SerializeField] private SecurityLevel testSecurityLevel = SecurityLevel.Normal;
        [SerializeField] private KeyCode testTriggerKey = KeyCode.H;

        [Header("입력")]
        [Tooltip("미니게임 세션 취소 키(UI_SPEC §3: 미니게임 Esc = 세션 취소). 취소는 실패가 아니다 — IsCancelling 참고")]
        [SerializeField] private KeyCode cancelKey = KeyCode.Escape;

        public bool IsHackingActive
        {
            get { return isHackingActive; }
            private set
            {
                if (value && !isHackingActive)
                {
                    ShowCursorForPopup();
                }
                else if (!value && isHackingActive)
                {
                    RestoreCursorAfterPopup();
                }

                isHackingActive = value;
                AnyHackingActive = value;
            }
        }

        private bool isHackingActive;

        // 현장에서 바로 뜨는 팝업(금고 등)은 1인칭 조작 중이라 커서가 잠겨 있다. 팝업 버튼을 누를 수 있게 풀고, 끝나면 되돌린다.
        // 본부 단말기 위에서 뜬 팝업은 이미 커서가 풀려 있으므로 건드리지 않는다.
        private bool cursorUnlockedForPopup;

        private void ShowCursorForPopup()
        {
            cursorUnlockedForPopup = Cursor.lockState != CursorLockMode.None;

            if (cursorUnlockedForPopup)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
        }

        private void RestoreCursorAfterPopup()
        {
            // 그사이 단말기 창 등 다른 UI 가 열렸으면 그쪽이 커서를 쓰고 있으므로 잠그지 않는다.
            if (cursorUnlockedForPopup && !GameplayInputBlocker.IsBlocked)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }

            cursorUnlockedForPopup = false;
        }

        /// <summary>
        /// 어느 HackingManager 든 미니게임이 진행 중이면 true.
        /// 미니게임 조작(방향키·Space·A/D)이 플레이어 이동·점프로 새지 않도록 InputManager 가 확인합니다.
        /// </summary>
        public static bool AnyHackingActive { get; private set; }

        /// <summary>팝업을 같은 캔버스의 다른 UI(본부 단말기 창 등) 위에 그리기 위한 정렬 값.</summary>
        private const int PopupSortingOffset = 100;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            AnyHackingActive = false;
            IsCancelling = false;
            IsCancellingForPlayerDeath = false;
            PreferredGameType = null;
        }

        private void OnDestroy()
        {
            // 씬이 바뀌어 진행 중이던 팝업과 함께 사라지면 입력 차단이 남지 않게 한다.
            if (isHackingActive)
            {
                AnyHackingActive = false;
                HackingGameBase.Paused = false;
            }
        }

        /// <summary>
        /// 미니게임 팝업이 뜬 직후 호출됩니다. (보안 등급, 선택된 미니게임 종류)
        /// 호출한 쪽과 무관하게 해킹 진행을 지켜봐야 하는 시스템(튜토리얼 안내 등)이 구독합니다.
        /// </summary>
        public static event System.Action<SecurityLevel, HackingGameType> HackingStarted;

        /// <summary>미니게임이 끝났을 때 호출됩니다. (보안 등급, 성공 여부)</summary>
        public static event System.Action<SecurityLevel, bool> HackingFinished;

        /// <summary>
        /// 플레이어 사망으로 해킹을 강제 종료하는 중이면 true. 이때 오는 실패 결과는 "해킹 실패"가 아니라 취소다.
        /// 결과 콜백·HackingFinished 안에서 확인해 실패 연출(대사·경보 등)을 건너뛴다.
        /// </summary>
        public static bool IsCancellingForPlayerDeath { get; private set; }

        /// <summary>
        /// 해킹을 취소하는 중이면 true(사망 또는 Esc). 이때 오는 실패 결과는 "해킹 실패"가 아니다 —
        /// 실패 쿨타임·경보·실패 대사를 건너뛴다. 사망 취소만 구분해야 하면 <see cref="IsCancellingForPlayerDeath"/>.
        /// </summary>
        public static bool IsCancelling { get; private set; }

        /// <summary>
        /// 프리팹에 붙은 미니게임 스크립트로 실제 종류를 판별한다. 씬의 풀 항목 라벨(gameType)이 프리팹과 어긋나도
        /// (예: Map_Scene 에서 SignalDivide 프리팹이 CommandOverride 로 등록됨) 이벤트·선호 종류 선택이 틀리지 않게 한다.
        /// </summary>
        public static bool TryGetGameType(HackingGameBase game, out HackingGameType type)
        {
            if (game is CommandOverrideGame)
            {
                type = HackingGameType.CommandOverride;
                return true;
            }

            if (game is SignalDivideGame)
            {
                type = HackingGameType.SignalDivide;
                return true;
            }

            if (game is DigitalSyncGame)
            {
                type = HackingGameType.DigitalSync;
                return true;
            }

            type = default;
            return false;
        }

        private static HackingGameType ResolveGameType(HackingGameData data)
        {
            HackingGameBase game = data.gamePrefab != null ? data.gamePrefab.GetComponentInChildren<HackingGameBase>(true) : null;
            HackingGameType actual;

            if (!TryGetGameType(game, out actual))
            {
                return data.gameType;
            }

            if (actual != data.gameType)
            {
                Debug.LogWarning($"[HackingManager] 풀 항목 라벨({data.gameType})이 프리팹 '{data.gamePrefab.name}'의 실제 종류({actual})와 다릅니다. 실제 종류로 처리합니다.");
            }

            return actual;
        }

        /// <summary>
        /// 설정되어 있고 후보에 해당 종류가 있으면 그 미니게임을 고릅니다. 없으면 기존처럼 무작위입니다.
        /// 튜토리얼이 단계별 안내(방향키 / Space 타이밍)와 미니게임을 맞추기 위해 사용합니다.
        /// </summary>
        public static HackingGameType? PreferredGameType { get; set; }

        private System.Action<bool> externalResultCallback;
        private SecurityLevel currentLevel;

        private GameObject currentPopupObj;
        private GameObject currentGameObj;

        private bool cancelRequested;

        private void Update()
        {
            if (IsHackingActive && cancelKey != KeyCode.None && Input.GetKeyDown(cancelKey) && !HackingGameBase.InputBlocked)
            {
                // 같은 프레임에 ESC 메뉴(GameMenuHost.Update)가 "해킹이 끝났다"고 보고 일시정지 창을 열지 않도록
                // 실제 취소는 모든 Update 가 끝난 뒤(LateUpdate)에 한다.
                cancelRequested = true;
            }

            if (!Application.isEditor && !Debug.isDebugBuild)
            {
                return;
            }

            if (!Input.GetKeyDown(testTriggerKey))
            {
                return;
            }

            Debug.Log($"[HackingManager] 테스트 키 입력됨: {testTriggerKey}");

            if (IsHackingActive)
            {
                Debug.LogWarning("[HackingManager] 이미 해킹 진행 중으로 판단되어 새 팝업을 열지 않습니다.");

                if (currentPopupObj == null)
                {
                    Debug.LogWarning("[HackingManager] 그런데 currentPopupObj가 없습니다. 상태를 강제로 초기화합니다.");
                    ForceResetHackingState();
                }

                return;
            }

            OpenHackingPopup(testSecurityLevel);
        }

        private void LateUpdate()
        {
            if (!cancelRequested)
            {
                return;
            }

            cancelRequested = false;

            if (IsHackingActive)
            {
                Debug.Log("[HackingManager] 미니게임 취소(Esc)");
                CancelActiveHack(false);
            }
        }

        /// <summary>
        /// 테스트용 또는 결과 콜백이 필요 없는 경우 사용합니다.
        /// </summary>
        public void OpenHackingPopup(SecurityLevel level)
        {
            TryOpenHackingPopup(level, null);
        }

        /// <summary>
        /// 지정된 보안 등급에 맞는 미니게임을 풀에서 골라 팝업으로 띄웁니다.
        /// </summary>
        public void OpenHackingPopup(SecurityLevel level, System.Action<bool> resultCallback)
        {
            TryOpenHackingPopup(level, resultCallback);
        }

        /// <summary>
        /// <see cref="OpenHackingPopup(SecurityLevel, System.Action{bool})"/> 와 같고, 실제로 팝업을 띄웠으면 true.
        /// false 면 결과 콜백은 오지 않는다(사망·이미 진행 중·풀 비어 있음 등) — 호출한 쪽은 "해킹 중" 상태를 세우지 않는다.
        /// </summary>
        public bool TryOpenHackingPopup(SecurityLevel level, System.Action<bool> resultCallback)
        {
            if (PlayerData.IsLocalPlayerDead) return false;
            Debug.Log($"[HackingManager] OpenHackingPopup 호출됨. Level={level}");

            if (IsHackingActive)
            {
                Debug.LogWarning("[HackingManager] 이미 해킹이 진행 중입니다.");
                return false;
            }

            if (popupViewPrefab == null)
            {
                Debug.LogError("[HackingManager] Popup View Prefab이 비어 있습니다.");
                return false;
            }

            if (canvasParent == null)
            {
                Debug.LogError("[HackingManager] Canvas Parent가 비어 있습니다.");
                return false;
            }

            if (hackingGamePool == null || hackingGamePool.Count == 0)
            {
                Debug.LogError("[HackingManager] Hacking Game Pool이 비어 있습니다.");
                return false;
            }

            Debug.Log($"[HackingManager] Hacking Game Pool Count = {hackingGamePool.Count}");

            List<HackingGameData> candidates = hackingGamePool.FindAll(data =>
                data != null &&
                data.securityLevel == level &&
                data.gamePrefab != null
            );

            Debug.Log($"[HackingManager] 후보 미니게임 수 = {candidates.Count}");

            if (candidates.Count == 0)
            {
                Debug.LogWarning($"[HackingManager] '{level}' 등급에 등록된 미니게임이 없습니다. Hacking Game Pool을 확인하세요.");
                return false;
            }

            if (PreferredGameType.HasValue)
            {
                HackingGameType preferred = PreferredGameType.Value;
                List<HackingGameData> preferredCandidates = candidates.FindAll(data => ResolveGameType(data) == preferred);

                if (preferredCandidates.Count > 0)
                {
                    candidates = preferredCandidates;
                }
            }

            HackingGameData selected = candidates[Random.Range(0, candidates.Count)];

            Debug.Log($"[HackingManager] 선택된 미니게임: {selected.gameType}, Prefab={selected.gamePrefab.name}");

            IsHackingActive = true;
            externalResultCallback = resultCallback;

            // 팝업 생성
            currentPopupObj = Instantiate(popupViewPrefab, canvasParent);
            currentPopupObj.SetActive(true);
            BringPopupToFront(currentPopupObj);

            // UI 프리팹이 부모 안에서 이상하게 배치되는 것을 방지
            RectTransform popupRect = currentPopupObj.GetComponent<RectTransform>();
            if (popupRect != null)
            {
                popupRect.anchorMin = Vector2.zero;
                popupRect.anchorMax = Vector2.one;
                popupRect.offsetMin = Vector2.zero;
                popupRect.offsetMax = Vector2.zero;
                popupRect.localScale = Vector3.one;
                popupRect.localRotation = Quaternion.identity;
            }

            HackingPopupView popupView = currentPopupObj.GetComponentInChildren<HackingPopupView>(true);

            if (popupView == null)
            {
                Debug.LogError("[HackingManager] Popup View Prefab 안에서 HackingPopupView 컴포넌트를 찾지 못했습니다.");

                Destroy(currentPopupObj);
                currentPopupObj = null;

                IsHackingActive = false;
                externalResultCallback = null;
                return false;
            }

            // 미니게임 생성
            currentGameObj = Instantiate(selected.gamePrefab);
            currentGameObj.SetActive(true);

            HackingGameBase gameInstance = currentGameObj.GetComponentInChildren<HackingGameBase>(true);

            if (gameInstance == null)
            {
                Debug.LogError($"[HackingManager] {selected.gamePrefab.name} 프리팹 안에서 HackingGameBase를 상속한 미니게임 스크립트를 찾지 못했습니다.");

                Destroy(currentPopupObj);
                Destroy(currentGameObj);

                currentPopupObj = null;
                currentGameObj = null;

                IsHackingActive = false;
                externalResultCallback = null;
                return false;
            }

            Debug.Log($"[HackingManager] 미니게임 인스턴스 생성 완료: {gameInstance.GetType().Name}");

            gameInstance.InitGame(level);
            popupView.InitializePopup(gameInstance, OnHackingFinished);

            currentLevel = level;

            HackingGameType startedType;
            if (!TryGetGameType(gameInstance, out startedType))
            {
                startedType = selected.gameType;
            }

            HackingStarted?.Invoke(level, startedType);
            return true;
        }

        /// <summary>
        /// 팝업이 같은 캔버스의 형제 UI(본부 단말기 창 등)보다 뒤에 있으면 가려진다.
        /// 계층 순서와 무관하게 항상 위에 그려지도록 팝업에 정렬 우선 캔버스를 붙인다(버튼 클릭을 위해 Raycaster 도 함께).
        /// </summary>
        private static void BringPopupToFront(GameObject popup)
        {
            Canvas parentCanvas = popup.transform.parent != null
                ? popup.transform.parent.GetComponentInParent<Canvas>()
                : null;

            Canvas popupCanvas = popup.GetComponent<Canvas>();

            if (popupCanvas == null)
            {
                popupCanvas = popup.AddComponent<Canvas>();
            }

            popupCanvas.overrideSorting = true;
            popupCanvas.sortingOrder = (parentCanvas != null ? parentCanvas.rootCanvas.sortingOrder : 0) + PopupSortingOffset;

            if (popup.GetComponent<UnityEngine.UI.GraphicRaycaster>() == null)
            {
                popup.AddComponent<UnityEngine.UI.GraphicRaycaster>();
            }
        }

        /// <summary>
        /// 미니게임이 성공 또는 실패로 끝났을 때 호출됩니다.
        /// </summary>
        private void OnHackingFinished(bool isSuccess)
        {
            if (!IsHackingActive) return;
            Debug.Log($"[HackingManager] 해킹 결과: {(isSuccess ? "성공" : "실패")}");

            // 콜백 안에서 곧바로 다음 해킹을 열 수 있다(재시도 등). 이번 세션의 상태를 먼저 정리하고 나서 알려야
            // 새로 연 팝업의 참조·등급을 이번 결과 처리가 지우거나 덮어쓰지 않는다.
            System.Action<bool> callback = externalResultCallback;
            SecurityLevel level = currentLevel;

            IsHackingActive = false;
            externalResultCallback = null;
            currentPopupObj = null;
            currentGameObj = null;

            callback?.Invoke(isSuccess);
            HackingFinished?.Invoke(level, isSuccess);
        }

        /// <summary>
        /// 플레이어가 죽어 진행 중인 해킹을 취소합니다. 결과는 실패(false)로 오지만 <see cref="IsCancellingForPlayerDeath"/>
        /// 와 <see cref="IsCancelling"/> 이 true 인 동안 전달되므로 받는 쪽은 실패 연출을 건너뛴다.
        /// </summary>
        public void CancelForPlayerDeath()
        {
            CancelActiveHack(true);
        }

        private void CancelActiveHack(bool forPlayerDeath)
        {
            if (!IsHackingActive) return;
            GameObject popup = currentPopupObj;
            GameObject game = currentGameObj;
            // 먼저 결과를 실패로 확정해 파괴 콜백의 중복 성공 처리를 막습니다.
            IsCancelling = true;
            IsCancellingForPlayerDeath = forPlayerDeath;
            try
            {
                OnHackingFinished(false);
            }
            finally
            {
                IsCancelling = false;
                IsCancellingForPlayerDeath = false;
            }
            if (popup != null) Destroy(popup);
            if (game != null) Destroy(game);
        }

        private void ForceResetHackingState()
        {
            IsHackingActive = false;
            externalResultCallback = null;

            currentPopupObj = null;
            currentGameObj = null;

            Debug.Log("[HackingManager] 해킹 상태 강제 초기화 완료");
        }
    }
}
