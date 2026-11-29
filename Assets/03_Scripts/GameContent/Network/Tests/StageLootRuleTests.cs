#if UNITY_INCLUDE_TESTS
using NUnit.Framework;

namespace Pawntom.Network.Tests
{
    /// <summary>정산 대상: 훔칠 수 있는 전리품(stealable)과 전설의 캣닢(탈출 아이템). 가젯·열쇠는 빠진다(§3.6, §3.7).</summary>
    public class StageLootRuleTests
    {
        [Test]
        public void IsLoot_Stealable_IsTrue()
        {
            Assert.IsTrue(StageLootRule.IsLoot(true, 12, 1));
        }

        [Test]
        public void IsLoot_ExitItem_IsTrue()
        {
            Assert.IsTrue(StageLootRule.IsLoot(false, 1, 1));
        }

        [Test]
        public void IsLoot_GadgetOrKey_IsFalse()
        {
            Assert.IsFalse(StageLootRule.IsLoot(false, 5, 1));
        }

        [Test]
        public void IsLoot_EmptySlotWhenExitIdUnset_IsFalse()
        {
            // exitItemId 0 은 빈 슬롯 값이다 — 설정이 빠졌다고 빈 칸을 전리품으로 세지 않는다.
            Assert.IsFalse(StageLootRule.IsLoot(false, 0, 0));
        }
    }
}
#endif
