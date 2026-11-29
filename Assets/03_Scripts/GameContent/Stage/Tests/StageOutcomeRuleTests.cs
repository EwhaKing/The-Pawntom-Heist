using NUnit.Framework;

namespace Pawntom.Stage.Tests
{
    /// <summary>
    /// 스테이지 종료 판정(GAME_DESIGN §3.7 종료 판정 표): 출발 확정 = 탈출 성공, 전원 사망 = 작전 실패.
    /// 한 번 정해진 결과는 바뀌지 않는다.
    /// </summary>
    public sealed class StageOutcomeRuleTests
    {
        [Test]
        public void StageOutcome_NetworkValues_AreFixed()
        {
            Assert.AreEqual(0, (int)StageOutcome.None);
            Assert.AreEqual(1, (int)StageOutcome.Success);
            Assert.AreEqual(2, (int)StageOutcome.Failure);
        }

        [Test]
        public void Evaluate_DepartureCleared_Success()
        {
            Assert.AreEqual(StageOutcome.Success, StageOutcomeRule.Evaluate(StageOutcome.None, true, 3, 2));
        }

        [Test]
        public void Evaluate_AllSpawnedDead_Failure()
        {
            Assert.AreEqual(StageOutcome.Failure, StageOutcomeRule.Evaluate(StageOutcome.None, false, 3, 0));
        }

        [Test]
        public void Evaluate_SomeAliveAndNotDeparted_None()
        {
            Assert.AreEqual(StageOutcome.None, StageOutcomeRule.Evaluate(StageOutcome.None, false, 3, 1));
        }

        [Test]
        public void Evaluate_NoPlayersSpawnedYet_None()
        {
            // 스폰 전(0명)은 "전원 사망"이 아니다.
            Assert.AreEqual(StageOutcome.None, StageOutcomeRule.Evaluate(StageOutcome.None, false, 0, 0));
        }

        [Test]
        public void Evaluate_DepartedAndAllDeadSameTick_SuccessWins()
        {
            Assert.AreEqual(StageOutcome.Success, StageOutcomeRule.Evaluate(StageOutcome.None, true, 2, 0));
        }

        [Test]
        public void Evaluate_AlreadySuccess_StaysSuccessEvenIfAllDieLater()
        {
            Assert.AreEqual(StageOutcome.Success, StageOutcomeRule.Evaluate(StageOutcome.Success, false, 2, 0));
        }

        [Test]
        public void Evaluate_AlreadyFailure_StaysFailureEvenIfDepartureLater()
        {
            Assert.AreEqual(StageOutcome.Failure, StageOutcomeRule.Evaluate(StageOutcome.Failure, true, 2, 2));
        }

        [Test]
        public void Evaluate_NegativeAlive_TreatedAsAllDead()
        {
            Assert.AreEqual(StageOutcome.Failure, StageOutcomeRule.Evaluate(StageOutcome.None, false, 2, -1));
        }

        [Test]
        public void Evaluate_UnknownStoredValue_KeptAsIs()
        {
            // 네트워크에서 알 수 없는 값이 들어와도 "이미 정해짐"으로 보고 덮어쓰지 않는다.
            var unknown = (StageOutcome)7;

            Assert.AreEqual(unknown, StageOutcomeRule.Evaluate(unknown, true, 2, 0));
        }

        [Test]
        public void IsDecided_NoneFalse_OthersTrue()
        {
            Assert.IsFalse(StageOutcomeRule.IsDecided(StageOutcome.None));
            Assert.IsTrue(StageOutcomeRule.IsDecided(StageOutcome.Success));
            Assert.IsTrue(StageOutcomeRule.IsDecided(StageOutcome.Failure));
        }
    }
}
