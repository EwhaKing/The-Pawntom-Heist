using Pawntom.Stage;
using UnityEngine;

namespace Hacking
{
    /// <summary>
    /// WASD 중 랜덤으로 선택된 2개의 키를 번갈아 눌러 게이지를 채우는 미니게임
    ///
    /// 같은 키를 연속으로 누르면 누른 만큼 게이지가 깎이고, 다른 키로 바꿔 눌러야 게이지가 오름
    /// 게이지는 가만히 있으면 초당 일정량 감소하므로 리듬을 놓치면 실패
    ///
    /// 판정 규칙은 <see cref="SignalDivideRule"/>(순수 C#, EditMode 테스트)에 있다.
    /// 게이지 UI는 이 스크립트가 직접 그리지 않고, HackingPopupView가 Progress 값을 읽어서 그림
    /// </summary>
    public class SignalDivideGame : HackingGameBase
    {
        [Header("SignalDivide 설정")]
        [SerializeField] private float maxGauge = 100f;
        [SerializeField] private float gaugeIncreasePerPress = 10f;
        [Tooltip("같은 키를 연달아 누를 때마다 깎이는 게이지")]
        [SerializeField] private float gaugePenaltyPerSameKeyPress = 10f;

        [Tooltip("일반 등급에서 가만히 있을 때 초당 줄어드는 게이지")]
        [SerializeField] private float normalGaugeDecreasePerSecond = 4f;

        [Tooltip("최종 금고 등급에서 가만히 있을 때 초당 줄어드는 게이지(일반보다 빠르다)")]
        [SerializeField] private float vaultGaugeDecreasePerSecond = 6f;

        private static readonly KeyCode[] CandidateKeys =
        {
            KeyCode.W,
            KeyCode.A,
            KeyCode.S,
            KeyCode.D
        };

        private KeyCode firstSignalKey = KeyCode.A;
        private KeyCode secondSignalKey = KeyCode.D;
        private SignalDivideRule rule;

        /// <summary>마지막으로 게이지를 올린 키. 다음에는 반대쪽 키를 눌러야 합니다.</summary>
        public KeyCode LastPressedKey => ToKeyCode(rule == null ? SignalDivideRule.NoKey : rule.LastAcceptedKey);

        /// <summary>게이지를 올린 입력 횟수. HackingPopupView가 키 피드백(초록)을 띄울 때 변화를 감지합니다.</summary>
        public int AcceptedPressCount => rule == null ? 0 : rule.AcceptedCount;

        /// <summary>같은 키를 연속으로 눌러 감점된 횟수. HackingPopupView가 키 피드백(빨강)을 띄울 때 변화를 감지합니다.</summary>
        public int RejectedPressCount => rule == null ? 0 : rule.RejectedCount;

        /// <summary>마지막으로 감점된 키.</summary>
        public KeyCode LastRejectedKey => ToKeyCode(rule == null ? SignalDivideRule.NoKey : rule.LastRejectedKey);

        /// <summary>HackingPopupView가 게이지 슬라이더를 갱신할 때 읽어가는 0~1 값</summary>
        public override float Progress => rule == null ? 0f : rule.Progress;

        /// <summary>이번 미니게임에서 선택된 첫 번째 키</summary>
        public KeyCode FirstSignalKey => firstSignalKey;

        /// <summary>이번 미니게임에서 선택된 두 번째 키</summary>
        public KeyCode SecondSignalKey => secondSignalKey;

        public override void InitGame(SecurityLevel level)
        {
            base.InitGame(level);

            SelectSignalKeys();

            // 등급별 난이도: 최종 금고에서는 게이지가 더 빨리 줄어든다.
            float decrease = level == SecurityLevel.VaultFinal ? vaultGaugeDecreasePerSecond : normalGaugeDecreasePerSecond;
            rule = new SignalDivideRule((int)firstSignalKey, (int)secondSignalKey, Mathf.Max(1f, maxGauge),
                gaugeIncreasePerPress, gaugePenaltyPerSameKeyPress, decrease);

            Debug.Log($"[SignalDivideGame] 선택된 키: {firstSignalKey} / {secondSignalKey}");
        }

        /// <summary>WASD 중 서로 다른 2개의 키를 랜덤으로 선택</summary>
        private void SelectSignalKeys()
        {
            int firstIndex = Random.Range(0, CandidateKeys.Length);
            // 첫 키를 뺀 나머지 3개 중에서 고른다(같은 키가 나올 때까지 다시 뽑는 반복이 없다).
            int secondIndex = (firstIndex + Random.Range(1, CandidateKeys.Length)) % CandidateKeys.Length;

            firstSignalKey = CandidateKeys[firstIndex];
            secondSignalKey = CandidateKeys[secondIndex];
        }

        protected override void UpdateTimer()
        {
            base.UpdateTimer();

            // base.UpdateTimer()에서 시간 초과로 이미 게임이 끝났을 수 있음
            if (!isActive || rule == null)
            {
                return;
            }

            rule.Tick(Time.deltaTime);
        }

        protected override void HandleInput()
        {
            if (Input.GetKeyDown(firstSignalKey))
            {
                CheckSignalInput(firstSignalKey);
            }
            else if (Input.GetKeyDown(secondSignalKey))
            {
                CheckSignalInput(secondSignalKey);
            }
        }

        /// <summary>
        /// UI 버튼에서 들어온 입력을 처리
        ///
        /// 기존 AButton / DButton 호환: KeyCode.A 는 첫 번째 랜덤 키 버튼, KeyCode.D 는 두 번째 랜덤 키 버튼으로 해석
        /// </summary>
        public override void ReceiveVirtualInput(KeyCode key)
        {
            if (key == KeyCode.A)
            {
                CheckSignalInput(firstSignalKey);
                return;
            }

            if (key == KeyCode.D)
            {
                CheckSignalInput(secondSignalKey);
                return;
            }

            CheckSignalInput(key);
        }

        /// <summary>첫 번째 UI 버튼에서 직접 호출할 수 있는 함수</summary>
        public void PressFirstSignalKey()
        {
            CheckSignalInput(firstSignalKey);
        }

        /// <summary>두 번째 UI 버튼에서 직접 호출할 수 있는 함수</summary>
        public void PressSecondSignalKey()
        {
            CheckSignalInput(secondSignalKey);
        }

        /// <summary>선택된 두 키의 교차 입력을 규칙에 넘긴다. 연타 게임이라 입력마다 로그를 남기지 않는다.</summary>
        private void CheckSignalInput(KeyCode pressed)
        {
            if (!isActive || InputBlocked || rule == null)
            {
                return;
            }

            if (rule.Press((int)pressed) == MinigameInputResult.Completed)
            {
                FinishGame(true);
            }
        }

        public string GetFirstSignalKeyText()
        {
            return KeyCodeToText(firstSignalKey);
        }

        public string GetSecondSignalKeyText()
        {
            return KeyCodeToText(secondSignalKey);
        }

        private static KeyCode ToKeyCode(int key)
        {
            return key == SignalDivideRule.NoKey ? KeyCode.None : (KeyCode)key;
        }

        private static string KeyCodeToText(KeyCode key)
        {
            switch (key)
            {
                case KeyCode.W: return "W";
                case KeyCode.A: return "A";
                case KeyCode.S: return "S";
                case KeyCode.D: return "D";
                default: return key.ToString();
            }
        }
    }
}
