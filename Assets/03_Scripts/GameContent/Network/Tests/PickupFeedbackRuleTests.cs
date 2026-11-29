#if UNITY_INCLUDE_TESTS
using NUnit.Framework;

namespace Pawntom.Network.Tests
{
    /// <summary>줍기 결과 통지(호스트 → 요청자). 숫자로 RPC 를 타므로 값이 바뀌면 안 된다.</summary>
    public class PickupFeedbackRuleTests
    {
        [TestCase(PickupFeedback.Accepted, 0)]
        [TestCase(PickupFeedback.MissingComponents, 1)]
        [TestCase(PickupFeedback.RequesterDead, 2)]
        [TestCase(PickupFeedback.ItemNotFound, 3)]
        [TestCase(PickupFeedback.ItemUnavailable, 4)]
        [TestCase(PickupFeedback.OutOfRange, 5)]
        [TestCase(PickupFeedback.Blocked, 6)]
        [TestCase(PickupFeedback.InventoryFull, 7)]
        [TestCase(PickupFeedback.AddFailed, 8)]
        public void WireValue_IsStable(PickupFeedback feedback, int expected)
        {
            Assert.AreEqual(expected, (int)feedback);
        }

        [Test]
        public void IsRejection_Accepted_IsFalse()
        {
            Assert.IsFalse(PickupFeedbackRule.IsRejection(PickupFeedback.Accepted));
        }

        [Test]
        public void IsRejection_OutOfRange_IsTrue()
        {
            Assert.IsTrue(PickupFeedbackRule.IsRejection(PickupFeedback.OutOfRange));
        }

        [Test]
        public void ResolveAddFailure_NoEmptySlot_IsInventoryFull()
        {
            Assert.AreEqual(PickupFeedback.InventoryFull, PickupFeedbackRule.ResolveAddFailure(false));
        }

        [Test]
        public void ResolveAddFailure_HasEmptySlot_IsAddFailed()
        {
            Assert.AreEqual(PickupFeedback.AddFailed, PickupFeedbackRule.ResolveAddFailure(true));
        }

        [TestCase(-1, PickupFeedback.AddFailed)]
        [TestCase(99, PickupFeedback.AddFailed)]
        [TestCase(7, PickupFeedback.InventoryFull)]
        public void FromWire_UnknownValue_FallsBackToAddFailed(int raw, PickupFeedback expected)
        {
            Assert.AreEqual(expected, PickupFeedbackRule.FromWire(raw));
        }
    }
}
#endif
