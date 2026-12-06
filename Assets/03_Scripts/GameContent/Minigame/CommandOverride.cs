using System.Text;
using Pawntom.Stage;
using UnityEngine;

namespace Hacking
{
    /// <summary>
    /// CommandOverrideGame
    ///
    /// 담당:
    /// - 정해진 방향키 시퀀스를 왼쪽부터 순서대로 입력하는 미니게임
    /// - 키보드 방향키 입력 지원
    /// - UI에 나열된 CommandSlot_0~7 버튼 클릭 입력 지원
    ///
    /// 판정 규칙은 <see cref="CommandSequenceRule"/>(순수 C#, EditMode 테스트)에 있다.
    /// 이 컴포넌트는 시퀀스를 무작위로 만들고 키 입력을 규칙에 넘긴다.
    /// - 올바른 순서로 누르면 다음 칸으로
    /// - 틀리면 처음 칸으로 돌아감
    /// - 마지막 칸까지 맞추면 성공 처리
    /// </summary>
    public class CommandOverrideGame : HackingGameBase
    {
        [Header("CommandOverride 설정")]
        [SerializeField] private int normalSequenceLength = 8;
        [SerializeField] private int vaultSequenceLength = 8;

        /// <summary>
        /// 이 미니게임에서 사용할 수 있는 방향키 목록입니다.
        /// </summary>
        private static readonly KeyCode[] PossibleKeys =
        {
            KeyCode.UpArrow,
            KeyCode.DownArrow,
            KeyCode.LeftArrow,
            KeyCode.RightArrow
        };

        private CommandSequenceRule rule;

        /// <summary>
        /// 현재까지 맞춘 칸 수 / 전체 칸 수입니다.
        /// </summary>
        public override float Progress => rule == null ? 0f : rule.Progress;

        /// <summary>
        /// 현재 시퀀스 길이입니다.
        /// HackingPopupView가 몇 개의 CommandSlot을 보여줄지 판단할 때 사용합니다.
        /// </summary>
        public int SequenceLength => rule == null ? 0 : rule.Length;

        /// <summary>
        /// 현재 눌러야 하는 칸 번호입니다.
        /// HackingPopupView가 현재 칸 강조 표시를 할 때 사용합니다.
        /// </summary>
        public int CurrentIndex => rule == null ? 0 : rule.CurrentIndex;

        /// <summary>
        /// 순서를 틀려 처음으로 돌아간 횟수입니다.
        /// HackingPopupView가 값이 늘어난 순간을 감지해 오답 연출(빨간 슬롯)을 보여줄 때 사용합니다.
        /// </summary>
        public int MistakeCount => rule == null ? 0 : rule.MistakeCount;

        /// <summary>
        /// 디버그·기존 TMP 표시 호환용 텍스트입니다(매 호출 문자열을 만든다 — 매 프레임 쓰지 않는다).
        /// </summary>
        public override string DisplayText
        {
            get
            {
                if (rule == null)
                {
                    return string.Empty;
                }

                StringBuilder sb = new StringBuilder();

                for (int i = 0; i < rule.Length; i++)
                {
                    string arrow = ArrowOf((KeyCode)rule.StepAt(i));

                    if (i < rule.CurrentIndex)
                    {
                        sb.Append("<color=#4CAF50>").Append(arrow).Append("</color>");
                    }
                    else if (i == rule.CurrentIndex)
                    {
                        sb.Append("<color=#FFEB3B>").Append(arrow).Append("</color>");
                    }
                    else
                    {
                        sb.Append(arrow);
                    }

                    sb.Append(' ');
                }

                return sb.ToString();
            }
        }

        /// <summary>
        /// 미니게임 초기화. 보안 등급에 따라 시퀀스 길이를 정하고 랜덤 방향키 시퀀스를 만든다.
        /// </summary>
        public override void InitGame(SecurityLevel level)
        {
            base.InitGame(level);

            int length = Mathf.Max(1, level == SecurityLevel.VaultFinal
                ? vaultSequenceLength
                : normalSequenceLength);

            int[] sequence = new int[length];

            for (int i = 0; i < length; i++)
            {
                sequence[i] = (int)PossibleKeys[Random.Range(0, PossibleKeys.Length)];
            }

            rule = new CommandSequenceRule(sequence);

            Debug.Log($"[CommandOverrideGame] 게임 시작. 시퀀스 길이: {length}");
        }

        /// <summary>
        /// 키보드 방향키 입력을 처리합니다.
        /// UI 버튼 입력은 PressSlot 또는 ReceiveVirtualInput을 통해 처리됩니다.
        /// </summary>
        protected override void HandleInput()
        {
            for (int i = 0; i < PossibleKeys.Length; i++)
            {
                if (Input.GetKeyDown(PossibleKeys[i]))
                {
                    CheckCommandInput(PossibleKeys[i]);
                    return;
                }
            }
        }

        /// <summary>UI 버튼에서 들어온 방향키 입력을 처리합니다.</summary>
        public override void ReceiveVirtualInput(KeyCode key)
        {
            CheckCommandInput(key);
        }

        /// <summary>
        /// 특정 인덱스의 방향키를 화살표 문자열로 반환합니다(상수 문자열 — 할당 없음).
        /// HackingPopupView가 CommandSlot_0~7에 어떤 화살표를 보여줄지 가져갈 때 사용합니다.
        /// </summary>
        public string GetArrowAt(int index)
        {
            if (rule == null || index < 0 || index >= rule.Length)
            {
                return string.Empty;
            }

            return ArrowOf((KeyCode)rule.StepAt(index));
        }

        /// <summary>
        /// UI에 표시된 시퀀스 슬롯을 클릭했을 때 호출됩니다.
        /// 반드시 지금 칸과 같은 슬롯을 눌러야 하고, 다른 칸을 누르면 처음부터 다시 시작합니다.
        /// </summary>
        public void PressSlot(int slotIndex)
        {
            if (!isActive || InputBlocked || rule == null)
            {
                return;
            }

            Apply(rule.PressSlot(slotIndex));
        }

        /// <summary>키보드 입력과 UI 입력이 모두 이 함수를 공유합니다.</summary>
        private void CheckCommandInput(KeyCode pressed)
        {
            if (!isActive || rule == null)
            {
                return;
            }

            Apply(rule.Press((int)pressed));
        }

        private void Apply(MinigameInputResult result)
        {
            if (result == MinigameInputResult.Completed)
            {
                FinishGame(true);
            }
        }

        private static string ArrowOf(KeyCode key)
        {
            switch (key)
            {
                case KeyCode.UpArrow: return "↑";
                case KeyCode.DownArrow: return "↓";
                case KeyCode.LeftArrow: return "←";
                case KeyCode.RightArrow: return "→";
                default: return string.Empty;
            }
        }
    }
}
