using NUnit.Framework;

namespace Pawntom.Settings.Tests
{
    public sealed class StageResultTextTests
    {
        [TestCase(0, "$0")]
        [TestCase(950, "$950")]
        [TestCase(12345, "$12,345")]
        [TestCase(-5, "$0")]
        public void Money_FormatsWithDollarAndGrouping(int value, string expected)
        {
            Assert.AreEqual(expected, StageResultText.Money(value));
        }

        [Test]
        public void Titles_FollowOutcome()
        {
            Assert.AreEqual("작전 성공", StageResultText.Title(true));
            Assert.AreEqual("작전 실패", StageResultText.Title(false));
        }

        [Test]
        public void Rows_FormatNameCountValue()
        {
            Assert.AreEqual("금괴 ×2 — $1,200", StageResultText.RowText("금괴", 2, 1200));
            Assert.AreEqual("그 외 7개 — $340", StageResultText.RestRowText(7, 340));
            Assert.AreEqual("아이템 #12", StageResultText.UnknownItemName(12));
        }

        [Test]
        public void Summary_ShowsBonusAppliedState()
        {
            StringAssert.EndsWith("적용", StageResultText.BonusText(true));
            StringAssert.EndsWith("미적용", StageResultText.BonusText(false));
            Assert.AreEqual("생존 3/4명", StageResultText.SurvivorText(3, 4));
            Assert.AreEqual("최종 정산  $1,440", StageResultText.FinalTotalText(1440));
        }

        [Test]
        public void RevealDelay_FailureWaitsLongerThanSuccess()
        {
            Assert.Greater(StageResultText.RevealDelay(false), 1.4f);
            Assert.Less(StageResultText.RevealDelay(true), StageResultText.RevealDelay(false));
        }

        [TestCase("InventoryFull", "가방이 가득 찼습니다")]
        [TestCase("OutOfRange", "너무 멀어요")]
        [TestCase("Blocked", "가로막혀 있어요")]
        [TestCase("ItemUnavailable", "이미 누군가 가져갔어요")]
        [TestCase("ItemNotFound", "이미 누군가 가져갔어요")]
        [TestCase("RequesterDead", "쓰러진 상태에서는 주울 수 없어요")]
        [TestCase("AddFailed", "주울 수 없어요")]
        [TestCase("MissingComponents", "주울 수 없어요")]
        [TestCase("Whatever", "주울 수 없어요")]
        public void PickupToast_MapsReason(string reason, string expected)
        {
            Assert.AreEqual(expected, PickupToastText.For(reason));
        }
    }
}
