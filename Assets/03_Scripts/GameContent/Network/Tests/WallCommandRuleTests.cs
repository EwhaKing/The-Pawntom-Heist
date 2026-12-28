#if UNITY_INCLUDE_TESTS
using NUnit.Framework;

namespace Pawntom.Network.Tests
{
    /// <summary>GAME_DESIGN §3.4 격벽 상태 머신(Locked → Unlocked → Open → 5초 후 Unlocked) 요청 판정.</summary>
    public class WallCommandRuleTests
    {
        // unlocked, open, fieldAllowed → expected
        [TestCase(WallCommand.Unlock, false, false, true, RequestVerdict.Accepted)]
        [TestCase(WallCommand.Unlock, true, false, true, RequestVerdict.AlreadyApplied)]
        [TestCase(WallCommand.FieldOpen, false, false, true, RequestVerdict.Locked)]
        [TestCase(WallCommand.FieldOpen, true, true, true, RequestVerdict.AlreadyApplied)]
        [TestCase(WallCommand.FieldOpen, true, false, true, RequestVerdict.Accepted)]
        [TestCase(WallCommand.FieldOpen, true, false, false, RequestVerdict.Disabled)]
        [TestCase(WallCommand.RemoteOpen, false, false, true, RequestVerdict.Locked)]
        [TestCase(WallCommand.RemoteOpen, true, false, true, RequestVerdict.Accepted)]
        [TestCase(WallCommand.RemoteOpen, true, true, true, RequestVerdict.AlreadyApplied)]
        [TestCase(WallCommand.RemoteClose, true, false, true, RequestVerdict.AlreadyApplied)]
        [TestCase(WallCommand.RemoteClose, true, true, true, RequestVerdict.Accepted)]
        [TestCase(WallCommand.RemoteClose, false, true, true, RequestVerdict.Accepted)]
        public void CheckTransition_State_Verdict(WallCommand command, bool unlocked, bool open, bool fieldAllowed, RequestVerdict expected)
        {
            Assert.AreEqual(expected, WallCommandRule.CheckTransition(command, unlocked, open, fieldAllowed));
        }

        [TestCase(WallCommand.Unlock, false, false)]
        [TestCase(WallCommand.FieldOpen, true, false)]
        [TestCase(WallCommand.RemoteOpen, true, false)]
        [TestCase(WallCommand.RemoteClose, true, true)]
        public void CheckTransition_BrokenDoor_RefusesEveryCommand(WallCommand command, bool unlocked, bool open)
        {
            RequestVerdict verdict = WallCommandRule.CheckTransition(command, unlocked, open, true, true);
            Assert.AreEqual(RequestVerdict.Destroyed, verdict);
            Assert.IsNotNull(WallCommandRule.RejectMessage(command, verdict), "왜 안 되는지 알려 줘야 한다");
        }

        [Test]
        public void Evaluate_SecondFieldOpenAfterFirstApplied_AlreadyApplied()
        {
            // 같은 요청이 두 번 오면 두 번째는 반영된 상태(열림)로 판정된다.
            Assert.AreEqual(RequestVerdict.AlreadyApplied,
                WallCommandRule.Evaluate(WallCommand.FieldOpen, true, true, true, HostRequestRulesTests.Ok()));
        }

        [Test]
        public void Evaluate_FieldOpenAwayFromDoor_OutOfRange()
        {
            RequesterFacts away = HostRequestRulesTests.Ok();
            away.InPlace = false;

            Assert.AreEqual(RequestVerdict.OutOfRange, WallCommandRule.Evaluate(WallCommand.FieldOpen, true, false, true, away));
        }

        [TestCase(WallCommand.Unlock, false, false)]
        [TestCase(WallCommand.RemoteOpen, true, false)]
        [TestCase(WallCommand.RemoteClose, true, true)]
        public void Evaluate_RemoteAwayFromTerminal_NotAtTerminal(WallCommand command, bool unlocked, bool open)
        {
            RequesterFacts away = HostRequestRulesTests.Ok();
            away.InPlace = false;

            Assert.AreEqual(RequestVerdict.NotAtTerminal, WallCommandRule.Evaluate(command, unlocked, open, true, away));
        }

        [TestCase(WallCommand.Unlock, false)]
        [TestCase(WallCommand.FieldOpen, true)]
        [TestCase(WallCommand.RemoteOpen, false)]
        [TestCase(WallCommand.RemoteClose, false)]
        public void IsField_Command_OnlyFieldOpen(WallCommand command, bool expected)
        {
            Assert.AreEqual(expected, WallCommandRule.IsField(command));
        }

        // 결과가 곧 화면에 보이거나 볼 사람이 없는 거부는 알리지 않는다(연타·중복·요청자 무효·사망).
        [TestCase(WallCommand.RemoteOpen, RequestVerdict.Accepted)]
        [TestCase(WallCommand.RemoteOpen, RequestVerdict.CoolingDown)]
        [TestCase(WallCommand.RemoteClose, RequestVerdict.AlreadyApplied)]
        [TestCase(WallCommand.FieldOpen, RequestVerdict.RequesterInvalid)]
        [TestCase(WallCommand.Unlock, RequestVerdict.RequesterDead)]
        public void RejectMessage_SilentVerdict_Null(WallCommand command, RequestVerdict verdict)
        {
            Assert.IsNull(WallCommandRule.RejectMessage(command, verdict));
        }

        // 플레이어가 행동을 바꿔야 하는 거부는 반드시 이유를 보여 준다.
        [TestCase(WallCommand.FieldOpen, RequestVerdict.Locked)]
        [TestCase(WallCommand.RemoteOpen, RequestVerdict.Locked)]
        [TestCase(WallCommand.FieldOpen, RequestVerdict.OutOfRange)]
        [TestCase(WallCommand.Unlock, RequestVerdict.NotAtTerminal)]
        [TestCase(WallCommand.RemoteClose, RequestVerdict.NotAtTerminal)]
        [TestCase(WallCommand.FieldOpen, RequestVerdict.Disabled)]
        public void RejectMessage_ActionableVerdict_HasText(WallCommand command, RequestVerdict verdict)
        {
            Assert.That(WallCommandRule.RejectMessage(command, verdict), Is.Not.Null.And.Not.Empty);
        }

        [Test]
        public void RejectMessage_LockedInField_PointsToTerminalHacking()
        {
            // 현장에서 잠긴 격벽을 만난 침투조에게는 "본부에서 해킹"이 다음 행동이다.
            StringAssert.Contains("해킹", WallCommandRule.RejectMessage(WallCommand.FieldOpen, RequestVerdict.Locked));
        }
    }
}
#endif
