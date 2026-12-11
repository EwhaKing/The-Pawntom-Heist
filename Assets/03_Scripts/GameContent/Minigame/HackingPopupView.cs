using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace Hacking
{
    /// <summary>
    /// HackingPopupView
    ///
    /// 담당:
    /// - 해킹 미니게임 팝업 UI 표시
    /// - 타이머 UI 갱신
    /// - SignalDivide 게이지 UI 갱신
    /// - SignalDivide 랜덤 키 텍스트 표시
    /// - CommandOverride의 8개 슬롯 UI 갱신
    /// - 현재 미니게임 종류에 따라 필요한 UI만 표시
    /// </summary>
    public class HackingPopupView : MonoBehaviour
    {
        [Header("Text UI")]
        [SerializeField] private TextMeshProUGUI guideText;
        [SerializeField] private TextMeshProUGUI timerText;

        [Header("Slider UI")]
        [SerializeField] private Slider timerSlider;
        [SerializeField] private Slider gaugeSlider;

        [Header("Command Override UI")]
        [SerializeField] private GameObject commandSequenceGroup;
        [SerializeField] private CommandSequenceSlotUI[] commandSlots;

        [Header("Signal Divide UI")]
        [SerializeField] private GameObject signalButtonGroup;

        [Tooltip("첫 번째 신호 버튼입니다. 예: AButton")]
        [SerializeField] private Button signalButton0Button;

        [Tooltip("두 번째 신호 버튼입니다. 예: DButton")]
        [SerializeField] private Button signalButton1Button;

        [Tooltip("첫 번째 신호 버튼의 TMP 텍스트입니다. 예: AButton 안의 Text")]
        [SerializeField] private TextMeshProUGUI signalButton0Text;

        [Tooltip("두 번째 신호 버튼의 TMP 텍스트입니다. 예: DButton 안의 Text")]
        [SerializeField] private TextMeshProUGUI signalButton1Text;

        [Header("Container")]
        [SerializeField] private Transform gameContainer;

        /// <summary>SignalDivide 키 하나의 상태별 그림. 배열 순서는 W, A, S, D 입니다.</summary>
        [System.Serializable]
        public class SignalKeySprites
        {
            public Sprite normal;
            public Sprite dim;
            public Sprite green;
            public Sprite red;
        }

        [Header("Sprite Skin (선택)")]
        [Tooltip("CommandOverride 전용 보드. 미니게임 종류에 따라 켜고 끕니다.")]
        [SerializeField] private GameObject commandFrame;

        [Tooltip("SignalDivide 전용 보드. 미니게임 종류에 따라 켜고 끕니다.")]
        [SerializeField] private GameObject signalFrame;

        [Tooltip("남은 시간을 원형으로 보여 주는 이미지(Image Type: Filled / Radial 360). 비워도 됩니다.")]
        [SerializeField] private Image timerPieFill;

        [Tooltip("SignalDivide 게이지 퍼센트 글자. 비워도 됩니다.")]
        [SerializeField] private TextMeshProUGUI gaugeText;

        [Tooltip("SignalDivide 키 버튼 그림. 순서: W, A, S, D. 비우면 키 글자 텍스트만 씁니다.")]
        [SerializeField] private SignalKeySprites[] signalKeySprites;

        [Header("Input")]
        [Tooltip("끄면 방향키 순서·두 키 번갈아 누르기 미니게임의 버튼을 마우스로 눌러도 입력이 되지 않는다(키보드 전용).\n" +
                 "타이밍 맞추기(원형)는 자체 버튼이라 이 설정과 무관하게 마우스로도 할 수 있다.")]
        [SerializeField] private bool allowMouseInput = false;

        [SerializeField, Min(0f)] private float keyFlashSeconds = 0.12f;
        [SerializeField, Min(0f)] private float commandErrorFlashSeconds = 0.3f;

        [Header("Backdrop")]
        [Tooltip("팝업 뒤 게임 화면을 어둡게 덮는 전체 화면 이미지. 비우면 자식 \"DimBackground\" 를 찾는다.")]
        [SerializeField] private Image dimBackground;

        [Tooltip("딤 최종 색. 알파는 0에서 이 값까지 페이드인한다.\n1인칭 실시간 게임이라 주변 움직임이 보이도록 완전히 가리지 않는다(0.6).")]
        [SerializeField] private Color dimColor = new Color(0f, 0f, 0f, 0.6f);

        [SerializeField, Min(0f)] private float dimFadeSeconds = 0.15f;

        private const string DimBackgroundName = "DimBackground";

        private HackingGameBase currentGame;
        private CommandOverrideGame commandGame;
        private SignalDivideGame signalGame;

        private float openedAt;
        private bool dimFading;

        // 같은 값을 매 프레임 다시 쓰지 않기 위한 마지막 표시 값(문자열 할당·캔버스 재빌드 방지)
        private int shownSeconds = int.MinValue;
        private int shownPercent = int.MinValue;
        private int shownCommandIndex = -1;
        private int shownCommandLength = -1;
        private bool shownCommandError;

        private int lastAcceptedPressCount;
        private int lastRejectedPressCount;
        private KeyCode flashKey = KeyCode.None;
        private bool flashIsError;
        private float keyFlashUntil;

        private int lastCommandMistakeCount;
        private float commandErrorUntil;
        private System.Action<bool> onResultCallback;

        private KeyCode lastDisplayedFirstKey = KeyCode.None;
        private KeyCode lastDisplayedSecondKey = KeyCode.None;

        /// <summary>
        /// HackingManager가 팝업을 띄우면서 미니게임 인스턴스와 결과 콜백을 넘겨줍니다.
        /// </summary>
        public void InitializePopup(HackingGameBase gameInstance, System.Action<bool> resultCallback)
        {
            currentGame = gameInstance;
            onResultCallback = resultCallback;
            commandGame = currentGame as CommandOverrideGame;
            signalGame = currentGame as SignalDivideGame;

            BeginDim();

            if (currentGame == null)
            {
                Debug.LogError("[HackingPopupView] currentGame이 null입니다.");
                return;
            }

            if (gameContainer != null)
            {
                currentGame.transform.SetParent(gameContainer, false);
            }

            currentGame.OnGameEnded += HandleGameEnded;

            InitializeCommandSlots();
            AutoBindSignalDivideUI();
            SetupUIByGameType();
        }

        private void Update()
        {
            UpdateDim();

            if (currentGame == null || !currentGame.IsActive)
            {
                return;
            }

            UpdateTimerUI(currentGame.CurrentTime, currentGame.TimeLimit);
            UpdateGaugeUI();
            UpdateCommandSequenceUI();
            UpdateSignalDivideTextIfNeeded();
            UpdateSignalKeyVisuals();
        }

        /// <summary>
        /// 딤을 화면 전체로 펴고(프리팹 배치와 무관하게) 투명에서 시작한다.
        /// </summary>
        private void BeginDim()
        {
            if (dimBackground == null)
            {
                Transform found = transform.Find(DimBackgroundName);
                dimBackground = found != null ? found.GetComponent<Image>() : null;
            }

            if (dimBackground == null)
            {
                return;
            }

            // 프리팹의 DimBackground 는 앵커는 화면 전체인데 크기 보정값이 -1920×-1080 이라 실제 크기가 0 이었다
            // (처음 만든 커밋부터 한 번도 보이지 않았다). 배치와 무관하게 여기서 화면 전체로 편다.
            RectTransform rect = dimBackground.rectTransform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            openedAt = Time.unscaledTime;
            dimFading = dimFadeSeconds > 0f;
            SetDimAlpha(dimFading ? 0f : dimColor.a);
        }

        private void UpdateDim()
        {
            if (!dimFading || dimBackground == null)
            {
                return;
            }

            float t = Mathf.Clamp01((Time.unscaledTime - openedAt) / dimFadeSeconds);
            SetDimAlpha(dimColor.a * t);
            dimFading = t < 1f;
        }

        private void SetDimAlpha(float alpha)
        {
            Color color = dimColor;
            color.a = alpha;
            dimBackground.color = color;
        }

        /// <summary>
        /// CommandSlot_0~7을 초기화합니다.
        /// 각 슬롯이 자기 인덱스를 알고 HackingPopupView에 클릭을 전달하게 합니다.
        /// </summary>
        private void InitializeCommandSlots()
        {
            if (commandSlots == null)
            {
                return;
            }

            for (int i = 0; i < commandSlots.Length; i++)
            {
                if (commandSlots[i] == null)
                {
                    continue;
                }

                commandSlots[i].Initialize(this, i);
            }
        }

        /// <summary>
        /// SignalDivide 버튼/텍스트 참조가 Inspector에 연결되지 않았을 때 자동으로 찾습니다.
        /// </summary>
        private void AutoBindSignalDivideUI()
        {
            if (signalButtonGroup == null)
            {
                return;
            }

            Button[] buttons = signalButtonGroup.GetComponentsInChildren<Button>(true);

            if (signalButton0Button == null && buttons.Length > 0)
            {
                signalButton0Button = buttons[0];
            }

            if (signalButton1Button == null && buttons.Length > 1)
            {
                signalButton1Button = buttons[1];
            }

            if (signalButton0Text == null && signalButton0Button != null)
            {
                signalButton0Text = signalButton0Button.GetComponentInChildren<TextMeshProUGUI>(true);
            }

            if (signalButton1Text == null && signalButton1Button != null)
            {
                signalButton1Text = signalButton1Button.GetComponentInChildren<TextMeshProUGUI>(true);
            }
        }

        /// <summary>
        /// 현재 실행 중인 미니게임 종류에 따라 필요한 UI만 보여줍니다.
        /// </summary>
        private void SetupUIByGameType()
        {
            bool isCommandGame = currentGame is CommandOverrideGame;
            bool isSignalGame = currentGame is SignalDivideGame;
            bool isDigitalSyncGame = currentGame is DigitalSyncGame;

            if (commandFrame != null)
            {
                commandFrame.SetActive(isCommandGame);
            }

            if (signalFrame != null)
            {
                signalFrame.SetActive(isSignalGame);
            }

            if (commandSequenceGroup != null)
            {
                commandSequenceGroup.SetActive(isCommandGame);
            }

            if (signalButtonGroup != null)
            {
                signalButtonGroup.SetActive(isSignalGame);
            }

            if (gaugeSlider != null)
            {
                gaugeSlider.gameObject.SetActive(isSignalGame);
            }

            if (isSignalGame)
            {
                SetupSignalDivideText();
            }

            if (guideText != null)
            {
                if (isCommandGame)
                {
                    guideText.text = "왼쪽부터 순서대로 입력하세요";
                }
                else if (isSignalGame)
                {
                    guideText.text = "표시된 두 키를 번갈아 눌러 게이지를 채우세요";
                }
                else if (isDigitalSyncGame)
                {
                    guideText.text = "회전하는 바늘이 색칠된 구간에 들어왔을 때 SPACE를 누르세요";
                }
                else
                {
                    guideText.text = "미니게임을 완료하세요";
                }
            }
        }

        /// <summary>
        /// SignalDivideGame의 랜덤 키가 바뀌었거나,
        /// 초기화 타이밍 때문에 아직 텍스트 반영이 안 된 경우 다시 갱신합니다.
        /// </summary>
        private void UpdateSignalDivideTextIfNeeded()
        {
            if (signalGame == null)
            {
                return;
            }

            if (signalGame.FirstSignalKey != lastDisplayedFirstKey ||
                signalGame.SecondSignalKey != lastDisplayedSecondKey)
            {
                SetupSignalDivideText();
            }
        }

        /// <summary>
        /// SignalDivideGame에서 랜덤으로 선택된 두 키를 버튼 텍스트에 표시합니다.
        /// </summary>
        private void SetupSignalDivideText()
        {
            if (signalGame == null)
            {
                return;
            }

            AutoBindSignalDivideUI();

            string firstKeyText = KeyCodeToText(signalGame.FirstSignalKey);
            string secondKeyText = KeyCodeToText(signalGame.SecondSignalKey);

            if (signalButton0Text != null)
            {
                signalButton0Text.text = firstKeyText;
            }
            else
            {
                Debug.LogWarning("[HackingPopupView] Signal Button 0 Text가 연결되지 않았습니다.");
            }

            if (signalButton1Text != null)
            {
                signalButton1Text.text = secondKeyText;
            }
            else
            {
                Debug.LogWarning("[HackingPopupView] Signal Button 1 Text가 연결되지 않았습니다.");
            }

            lastDisplayedFirstKey = signalGame.FirstSignalKey;
            lastDisplayedSecondKey = signalGame.SecondSignalKey;

            ApplySignalKeySprite(signalButton0Button, signalGame.FirstSignalKey, signalGame);
            ApplySignalKeySprite(signalButton1Button, signalGame.SecondSignalKey, signalGame);

            Debug.Log($"[HackingPopupView] Signal 버튼 텍스트 갱신: {firstKeyText} / {secondKeyText}");
        }

        /// <summary>
        /// 키 입력 피드백을 감지해 키 버튼 그림을 갱신합니다.
        /// 지금 막 눌러서 게이지를 올린 키는 잠깐 초록, 같은 키를 연달아 눌러 무시된 키는 잠깐 빨강,
        /// 그 외에는 방금 누른 키를 흐리게(다음엔 반대쪽 키) 보여 줍니다.
        /// </summary>
        private void UpdateSignalKeyVisuals()
        {
            if (signalGame == null || signalKeySprites == null || signalKeySprites.Length == 0)
            {
                return;
            }

            if (signalGame.AcceptedPressCount != lastAcceptedPressCount)
            {
                lastAcceptedPressCount = signalGame.AcceptedPressCount;
                flashKey = signalGame.LastPressedKey;
                flashIsError = false;
                keyFlashUntil = Time.unscaledTime + keyFlashSeconds;
            }

            if (signalGame.RejectedPressCount != lastRejectedPressCount)
            {
                lastRejectedPressCount = signalGame.RejectedPressCount;
                flashKey = signalGame.LastRejectedKey;
                flashIsError = true;
                keyFlashUntil = Time.unscaledTime + keyFlashSeconds;
            }

            ApplySignalKeySprite(signalButton0Button, signalGame.FirstSignalKey, signalGame);
            ApplySignalKeySprite(signalButton1Button, signalGame.SecondSignalKey, signalGame);
        }

        private void ApplySignalKeySprite(Button button, KeyCode key, SignalDivideGame signalGame)
        {
            if (button == null || signalKeySprites == null)
            {
                return;
            }

            int index = SignalKeyIndex(key);

            if (index < 0 || index >= signalKeySprites.Length || signalKeySprites[index] == null)
            {
                return;
            }

            Image image = button.targetGraphic as Image;

            if (image == null)
            {
                image = button.GetComponent<Image>();
            }

            if (image == null)
            {
                return;
            }

            SignalKeySprites sprites = signalKeySprites[index];
            Sprite sprite = sprites.normal;

            if (Time.unscaledTime < keyFlashUntil && flashKey == key)
            {
                sprite = flashIsError ? sprites.red : sprites.green;
            }
            else if (signalGame.LastPressedKey == key)
            {
                sprite = sprites.dim;
            }

            if (sprite != null && image.sprite != sprite)
            {
                image.sprite = sprite;
            }
        }

        private static int SignalKeyIndex(KeyCode key)
        {
            switch (key)
            {
                case KeyCode.W: return 0;
                case KeyCode.A: return 1;
                case KeyCode.S: return 2;
                case KeyCode.D: return 3;
                default: return -1;
            }
        }

        /// <summary>
        /// KeyCode를 UI 표시용 텍스트로 변환합니다.
        /// </summary>
        private string KeyCodeToText(KeyCode key)
        {
            switch (key)
            {
                case KeyCode.W:
                    return "W";

                case KeyCode.A:
                    return "A";

                case KeyCode.S:
                    return "S";

                case KeyCode.D:
                    return "D";

                default:
                    return key.ToString();
            }
        }

        /// <summary>
        /// 남은 시간 UI를 갱신합니다.
        /// </summary>
        private void UpdateTimerUI(float currentTime, float maxTime)
        {
            int seconds = Mathf.CeilToInt(currentTime);

            if (timerText != null && seconds != shownSeconds)
            {
                shownSeconds = seconds;
                timerText.SetText("{0}", seconds);
            }

            float ratio = maxTime > 0f ? currentTime / maxTime : 0f;

            if (timerSlider != null)
            {
                timerSlider.value = ratio;
            }

            if (timerPieFill != null)
            {
                timerPieFill.fillAmount = Mathf.Clamp01(ratio);
            }
        }

        /// <summary>
        /// SignalDivideGame의 게이지 UI를 갱신합니다.
        /// </summary>
        private void UpdateGaugeUI()
        {
            if (gaugeSlider == null)
            {
                return;
            }

            if (signalGame != null)
            {
                gaugeSlider.value = signalGame.Progress;

                int percent = Mathf.RoundToInt(signalGame.Progress * 100f);

                if (gaugeText != null && percent != shownPercent)
                {
                    shownPercent = percent;
                    gaugeText.SetText("{0}%", percent);
                }
            }
        }

        /// <summary>
        /// CommandOverrideGame의 현재 시퀀스를 8개 버튼 UI에 표시합니다.
        /// </summary>
        private void UpdateCommandSequenceUI()
        {
            if (commandGame == null)
            {
                return;
            }

            if (commandSlots == null)
            {
                return;
            }

            // 순서를 틀리면 모든 칸을 잠깐 빨갛게 보여 준다.
            if (commandGame.MistakeCount != lastCommandMistakeCount)
            {
                lastCommandMistakeCount = commandGame.MistakeCount;
                commandErrorUntil = Time.unscaledTime + commandErrorFlashSeconds;
            }

            bool isError = Time.unscaledTime < commandErrorUntil;

            // 상태(현재 칸·오답 표시)가 바뀐 프레임에만 칸을 다시 그린다. 매 프레임 같은 값을 쓰면
            // 8칸의 크기·색 설정이 캔버스 재빌드를 부른다.
            if (commandGame.CurrentIndex == shownCommandIndex &&
                commandGame.SequenceLength == shownCommandLength &&
                isError == shownCommandError)
            {
                return;
            }

            shownCommandIndex = commandGame.CurrentIndex;
            shownCommandLength = commandGame.SequenceLength;
            shownCommandError = isError;

            for (int i = 0; i < commandSlots.Length; i++)
            {
                if (commandSlots[i] == null)
                {
                    continue;
                }

                bool isVisible = i < commandGame.SequenceLength;
                bool isCompleted = i < commandGame.CurrentIndex;
                bool isCurrent = i == commandGame.CurrentIndex;

                string arrow = isVisible ? commandGame.GetArrowAt(i) : string.Empty;

                commandSlots[i].SetSlot(arrow, isVisible, isCompleted, isCurrent, isError);
            }
        }

        /// <summary>
        /// CommandSequenceSlotUI에서 특정 슬롯을 클릭했을 때 호출됩니다.
        /// </summary>
        public void PressCommandSlot(int slotIndex)
        {
            // 방향키·두 키 미니게임은 키보드로만 한다. 마우스로 버튼을 눌러도 입력으로 치지 않는다.
            if (!allowMouseInput)
            {
                return;
            }

            if (commandGame == null)
            {
                Debug.LogWarning("[HackingPopupView] 현재 미니게임은 CommandOverrideGame이 아닙니다.");
                return;
            }

            commandGame.PressSlot(slotIndex);
        }

        /// <summary>
        /// SignalDivideGame의 첫 번째 버튼 입력입니다.
        /// 기존 AButton OnClick과 호환하기 위해 이름을 유지합니다.
        /// </summary>
        public void PressA()
        {
            SendVirtualInput(KeyCode.A);
        }

        /// <summary>
        /// SignalDivideGame의 두 번째 버튼 입력입니다.
        /// 기존 DButton OnClick과 호환하기 위해 이름을 유지합니다.
        /// </summary>
        public void PressD()
        {
            SendVirtualInput(KeyCode.D);
        }

        /// <summary>
        /// UI 버튼 입력을 현재 미니게임에 전달합니다.
        /// SignalDivideGame에서는 KeyCode.A를 첫 번째 랜덤 키,
        /// KeyCode.D를 두 번째 랜덤 키로 해석합니다.
        /// </summary>
        private void SendVirtualInput(KeyCode key)
        {
            // 키보드 전용. 마우스 클릭은 입력으로 치지 않는다.
            if (!allowMouseInput)
            {
                return;
            }

            if (currentGame == null)
            {
                Debug.LogWarning("[HackingPopupView] 현재 실행 중인 미니게임이 없습니다.");
                return;
            }

            // 다른 화면(튜토리얼 대사)이 미니게임을 멈춰 둔 동안에는 버튼 입력도 받지 않는다.
            if (HackingGameBase.InputBlocked)
            {
                return;
            }

            currentGame.ReceiveVirtualInput(key);
        }

        private void HandleGameEnded(bool isSuccess)
        {
            if (currentGame != null)
            {
                currentGame.OnGameEnded -= HandleGameEnded;
            }

            onResultCallback?.Invoke(isSuccess);
            ClosePopup();
        }

        public void ClosePopup()
        {
            Destroy(gameObject);
        }
    }
}