using System.Globalization;

namespace Pawntom.Settings
{
    /// <summary>
    /// Map_Scene 결과 화면의 표시 문자열과 타이밍 규칙(순수 C#). 엔진·네트워크 타입에 의존하지 않아 EditMode 로 검증한다.
    /// 화면은 UI/Stage/StageResultView.
    /// </summary>
    public static class StageResultText
    {
        /// <summary>실패 결과를 마지막 생존자 사망 연출 뒤에 보이도록 늦추는 시간(비배율 초).</summary>
        public const float FailureRevealDelaySeconds = 1.8f;

        /// <summary>성공 결과는 거의 바로 — 짧은 페이드 직전의 지연.</summary>
        public const float SuccessRevealDelaySeconds = 0.2f;

        public const string SuccessTitle = "작전 성공";
        public const string FailureTitle = "작전 실패";
        public const string FailureNotice = "전원 사망 — 전리품을 잃었습니다";
        public const string EmptyLoot = "가져온 전리품이 없습니다";
        public const string BonusLabel = "전원 생존 보너스 x1.2";
        public const string HostButton = "모두 로비로";
        public const string ClientButton = "로비로 나가기";
        public const string ReturningButton = "돌아가는 중…";
        public const string ClientHint = "방장이 끝내면 함께 돌아갑니다";

        public static float RevealDelay(bool success)
        {
            return success ? SuccessRevealDelaySeconds : FailureRevealDelaySeconds;
        }

        public static string Title(bool success)
        {
            return success ? SuccessTitle : FailureTitle;
        }

        /// <summary>"$1,234". 음수는 0 으로 본다.</summary>
        public static string Money(int value)
        {
            return "$" + (value < 0 ? 0 : value).ToString("N0", CultureInfo.InvariantCulture);
        }

        /// <summary>정산 한 줄: "이름 ×N — $V".</summary>
        public static string RowText(string itemName, int count, int value)
        {
            string name = string.IsNullOrEmpty(itemName) ? "?" : itemName;
            return name + " ×" + count.ToString(CultureInfo.InvariantCulture) + " — " + Money(value);
        }

        /// <summary>"그 외 N개 — $V" 합침 줄.</summary>
        public static string RestRowText(int count, int value)
        {
            return "그 외 " + count.ToString(CultureInfo.InvariantCulture) + "개 — " + Money(value);
        }

        /// <summary>ItemDatabase 에 없는 아이템의 대체 이름.</summary>
        public static string UnknownItemName(int itemId)
        {
            return "아이템 #" + itemId.ToString(CultureInfo.InvariantCulture);
        }

        public static string BaseTotalText(int baseTotal)
        {
            return "기본 합계  " + Money(baseTotal);
        }

        /// <summary>보너스 줄. 적용 여부를 항상 보여 준다.</summary>
        public static string BonusText(bool applied)
        {
            return applied ? BonusLabel + "  적용" : BonusLabel + "  미적용";
        }

        public static string FinalTotalText(int finalTotal)
        {
            return "최종 정산  " + Money(finalTotal);
        }

        public static string SurvivorText(int alive, int spawned)
        {
            return "생존 " + alive.ToString(CultureInfo.InvariantCulture) + "/" + spawned.ToString(CultureInfo.InvariantCulture) + "명";
        }
    }

    /// <summary>줍기 거절 토스트 문구. 사유는 PickupFeedback 의 이름(문자열)으로 받는다 — 이 어셈블리는 Network 를 참조하지 않는다.</summary>
    public static class PickupToastText
    {
        public const float HoldSeconds = 1.8f;

        public static string For(string feedbackName)
        {
            switch (feedbackName)
            {
                case "InventoryFull":
                    return "가방이 가득 찼습니다";
                case "OutOfRange":
                    return "너무 멀어요";
                case "Blocked":
                    return "가로막혀 있어요";
                case "ItemUnavailable":
                case "ItemNotFound":
                    return "이미 누군가 가져갔어요";
                case "RequesterDead":
                    return "쓰러진 상태에서는 주울 수 없어요";
                default:
                    return "주울 수 없어요";
            }
        }
    }
}
