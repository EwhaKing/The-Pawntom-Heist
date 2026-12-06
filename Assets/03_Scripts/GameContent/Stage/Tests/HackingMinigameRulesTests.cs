using System;
using NUnit.Framework;

namespace Pawntom.Stage.Tests
{
    /// <summary>해킹 미니게임 3종(GAME_DESIGN §3.5)의 판정 규칙.</summary>
    public sealed class CommandSequenceRuleTests
    {
        private const int Up = 1, Down = 2, Left = 3, Right = 4;

        [Test]
        public void Ctor_EmptySequence_Throws()
        {
            Assert.Throws<ArgumentException>(() => new CommandSequenceRule(new int[0]));
            Assert.Throws<ArgumentException>(() => new CommandSequenceRule(null));
        }

        [Test]
        public void Ctor_CopiesSequence_CallerArrayChangesDoNotLeak()
        {
            int[] seq = { Up, Down };
            var rule = new CommandSequenceRule(seq);
            seq[0] = Left;

            Assert.AreEqual(Up, rule.StepAt(0));
        }

        [Test]
        public void Press_AllCorrect_CompletesOnLastStep()
        {
            var rule = new CommandSequenceRule(new[] { Up, Right, Down });

            Assert.AreEqual(MinigameInputResult.Advanced, rule.Press(Up));
            Assert.AreEqual(MinigameInputResult.Advanced, rule.Press(Right));
            Assert.AreEqual(MinigameInputResult.Completed, rule.Press(Down));
            Assert.IsTrue(rule.IsComplete);
            Assert.AreEqual(1f, rule.Progress);
        }

        [Test]
        public void Press_Wrong_ResetsToFirstAndCountsMistake()
        {
            var rule = new CommandSequenceRule(new[] { Up, Right, Down });
            rule.Press(Up);
            rule.Press(Right);

            Assert.AreEqual(MinigameInputResult.Mistake, rule.Press(Left));
            Assert.AreEqual(0, rule.CurrentIndex);
            Assert.AreEqual(1, rule.MistakeCount);
        }

        [Test]
        public void Press_AfterComplete_IsIgnored()
        {
            var rule = new CommandSequenceRule(new[] { Up });
            rule.Press(Up);

            Assert.AreEqual(MinigameInputResult.Ignored, rule.Press(Down));
            Assert.AreEqual(0, rule.MistakeCount);
        }

        [Test]
        public void PressSlot_NotCurrentSlot_IsMistake()
        {
            var rule = new CommandSequenceRule(new[] { Up, Right });

            Assert.AreEqual(MinigameInputResult.Mistake, rule.PressSlot(1));
            Assert.AreEqual(1, rule.MistakeCount);
        }

        [Test]
        public void PressSlot_CurrentSlot_Advances()
        {
            var rule = new CommandSequenceRule(new[] { Up, Right });

            Assert.AreEqual(MinigameInputResult.Advanced, rule.PressSlot(0));
            Assert.AreEqual(MinigameInputResult.Completed, rule.PressSlot(1));
        }

        [Test]
        public void PressSlot_OutOfRange_IsIgnored()
        {
            var rule = new CommandSequenceRule(new[] { Up, Right });

            Assert.AreEqual(MinigameInputResult.Ignored, rule.PressSlot(-1));
            Assert.AreEqual(MinigameInputResult.Ignored, rule.PressSlot(2));
            Assert.AreEqual(0, rule.MistakeCount);
        }
    }

    public sealed class SignalDivideRuleTests
    {
        private const int A = 97, D = 100, W = 119;

        private static SignalDivideRule Rule(float decrease = 4f)
        {
            // 프리팹 값: 최대 100, 한 번에 +10, 같은 키 연타 -10
            return new SignalDivideRule(A, D, 100f, 10f, 10f, decrease);
        }

        [Test]
        public void Ctor_SameKeys_Throws()
        {
            Assert.Throws<ArgumentException>(() => new SignalDivideRule(A, A, 100f, 10f, 10f, 4f));
        }

        [Test]
        public void Press_Alternating_FillsGaugeAndCompletesAtMax()
        {
            var rule = Rule();
            MinigameInputResult last = MinigameInputResult.Ignored;

            for (int i = 0; i < 10; i++)
            {
                last = rule.Press(i % 2 == 0 ? A : D);
            }

            Assert.AreEqual(MinigameInputResult.Completed, last);
            Assert.AreEqual(100f, rule.Gauge);
            Assert.AreEqual(10, rule.AcceptedCount);
        }

        [Test]
        public void Press_FirstPress_EitherKeyAccepted()
        {
            Assert.AreEqual(MinigameInputResult.Advanced, Rule().Press(D));
        }

        [Test]
        public void Press_SameKeyTwice_PenaltyAndNotAccepted()
        {
            var rule = Rule();
            rule.Press(A);
            rule.Press(D);

            Assert.AreEqual(MinigameInputResult.Mistake, rule.Press(D));
            Assert.AreEqual(10f, rule.Gauge);
            Assert.AreEqual(D, rule.LastRejectedKey);
            Assert.AreEqual(1, rule.RejectedCount);
            Assert.AreEqual(D, rule.LastAcceptedKey, "감점된 키는 마지막 성공 키를 바꾸지 않는다 — 다음엔 여전히 A 를 눌러야 한다");
        }

        [Test]
        public void Press_Penalty_NeverBelowZero()
        {
            var rule = Rule();
            rule.Press(A);
            rule.Press(A);
            rule.Press(A);

            Assert.AreEqual(0f, rule.Gauge);
        }

        [Test]
        public void Press_OtherKey_Ignored()
        {
            var rule = Rule();

            Assert.AreEqual(MinigameInputResult.Ignored, rule.Press(W));
            Assert.AreEqual(0, rule.AcceptedCount);
            Assert.AreEqual(0, rule.RejectedCount);
        }

        [Test]
        public void Tick_DecaysGaugeAndClampsAtZero()
        {
            var rule = Rule(decrease: 4f);
            rule.Press(A);

            rule.Tick(1f);
            Assert.AreEqual(6f, rule.Gauge, 1e-4f);

            rule.Tick(10f);
            Assert.AreEqual(0f, rule.Gauge);
        }

        [Test]
        public void Tick_AfterComplete_DoesNotDecay()
        {
            var rule = new SignalDivideRule(A, D, 10f, 10f, 10f, 4f);
            rule.Press(A);

            rule.Tick(1f);

            Assert.IsTrue(rule.IsComplete);
            Assert.AreEqual(10f, rule.Gauge);
        }
    }

    public sealed class DialSyncRuleTests
    {
        [TestCase(350f, 180f, 0.1f, 8f)]
        [TestCase(0f, 180f, 2f, 0f)]
        [TestCase(10f, 180f, 5f, 190f)]
        public void Advance_WrapsInto0To360(float angle, float speed, float dt, float expected)
        {
            float result = DialSyncRule.Advance(angle, speed, dt);

            Assert.AreEqual(expected, result, 1e-3f);
            Assert.That(result, Is.GreaterThanOrEqualTo(0f).And.LessThan(360f));
        }

        [TestCase(10f, 350f, -20f)]
        [TestCase(350f, 10f, 20f)]
        [TestCase(0f, 180f, 180f)]
        public void DeltaAngle_ShortestSignedDifference(float from, float to, float expected)
        {
            Assert.AreEqual(expected, DialSyncRule.DeltaAngle(from, to), 1e-3f);
        }

        [Test]
        public void IsInside_ZoneAcrossZero_BothSidesCount()
        {
            // 중심 0도, 폭 35도(일반 등급) → -17.5 ~ +17.5
            Assert.IsTrue(DialSyncRule.IsInside(350f, 0f, 35f));
            Assert.IsTrue(DialSyncRule.IsInside(17.5f, 0f, 35f));
            Assert.IsFalse(DialSyncRule.IsInside(18f, 0f, 35f));
            Assert.IsFalse(DialSyncRule.IsInside(341f, 0f, 35f));
        }
    }
}
