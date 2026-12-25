using NUnit.Framework;
using Pawntom.Player.Core;

namespace Pawntom.Player.Tests
{
    public sealed class CheatCodeSequenceTests
    {
        private static bool FeedAll(CheatCodeSequence sequence, string keys, float start = 0f, float step = 0.1f)
        {
            bool completed = false;
            float time = start;

            foreach (char key in keys)
            {
                completed = sequence.Feed(key == '_' ? CheatCodeSequence.OtherKey : key, time);
                time += step;
            }

            return completed;
        }

        [Test]
        public void Default_ClxmInOrder_Completes()
        {
            Assert.IsTrue(FeedAll(new CheatCodeSequence(), "CLXM"));
        }

        [Test]
        public void Lowercase_Completes()
        {
            Assert.IsTrue(FeedAll(new CheatCodeSequence(), "clxm"));
        }

        [Test]
        public void CompletesOnlyOnLastKey()
        {
            var sequence = new CheatCodeSequence();
            Assert.IsFalse(sequence.Feed('C', 0f));
            Assert.IsFalse(sequence.Feed('L', 0.1f));
            Assert.IsFalse(sequence.Feed('X', 0.2f));
            Assert.IsTrue(sequence.Feed('M', 0.3f));
            Assert.AreEqual(0, sequence.Matched);
        }

        [TestCase("CLX_M")]
        [TestCase("CLAXM")]
        [TestCase("CLMX")]
        [TestCase("LXM")]
        public void WrongOrderOrInterruption_DoesNotComplete(string keys)
        {
            Assert.IsFalse(FeedAll(new CheatCodeSequence(), keys));
        }

        [TestCase("CCLXM")]
        [TestCase("CLCLXM")]
        [TestCase("WASDCLXM")]
        [TestCase("CLX_CLXM")]
        public void RestartsFromFirstLetter(string keys)
        {
            Assert.IsTrue(FeedAll(new CheatCodeSequence(), keys));
        }

        [Test]
        public void GapLongerThanLimit_StartsOver()
        {
            var sequence = new CheatCodeSequence("CLXM", 1.5f);
            sequence.Feed('C', 0f);
            sequence.Feed('L', 0.5f);
            Assert.IsFalse(sequence.Feed('X', 2.5f)); // 2.0초 공백 → 처음부터, X 는 첫 글자가 아니다
            Assert.AreEqual(0, sequence.Matched);
            Assert.IsFalse(sequence.Feed('M', 2.6f));
        }

        [Test]
        public void GapWithinLimit_Continues()
        {
            Assert.IsTrue(FeedAll(new CheatCodeSequence("CLXM", 1.5f), "CLXM", 0f, 1.4f));
        }

        [Test]
        public void CanCompleteTwice_ForToggle()
        {
            var sequence = new CheatCodeSequence();
            Assert.IsTrue(FeedAll(sequence, "CLXM", 0f));
            Assert.IsTrue(FeedAll(sequence, "CLXM", 1f));
        }

        [Test]
        public void Modifiers_CheatOn_TripleSpeedNoDamageNoStamina()
        {
            Assert.AreEqual(3f, CheatModifiers.MoveSpeedMultiplier(true));
            Assert.IsFalse(CheatModifiers.TakesDamage(true));
            Assert.IsFalse(CheatModifiers.ConsumesStamina(true));
        }

        [Test]
        public void VaultKey_OnlyWhileCheatingAndAlive()
        {
            Assert.IsTrue(CheatModifiers.CanSummonVaultKey(cheatEnabled: true, isDead: false));
            Assert.IsFalse(CheatModifiers.CanSummonVaultKey(cheatEnabled: false, isDead: false));
            Assert.IsFalse(CheatModifiers.CanSummonVaultKey(cheatEnabled: true, isDead: true));
        }

        [Test]
        public void VaultKeyLetter_NotPartOfTheCode()
        {
            // 치트를 켜고 끄는 글자와 겹치면, 켜는 도중에 열쇠가 들어온다.
            Assert.AreEqual(-1, CheatCodeSequence.DefaultCode.IndexOf(CheatModifiers.VaultKeyLetter));
        }

        [Test]
        public void Modifiers_CheatOff_Unchanged()
        {
            Assert.AreEqual(1f, CheatModifiers.MoveSpeedMultiplier(false));
            Assert.IsTrue(CheatModifiers.TakesDamage(false));
            Assert.IsTrue(CheatModifiers.ConsumesStamina(false));
        }
    }
}
