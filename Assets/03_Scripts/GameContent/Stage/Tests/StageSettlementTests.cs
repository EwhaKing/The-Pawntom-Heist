using System.Collections.Generic;
using NUnit.Framework;

namespace Pawntom.Stage.Tests
{
    /// <summary>
    /// 탈출 정산(GAME_DESIGN §2 "전리품 가치 정산 + 전원 생존 보너스 x1.2", §3.6 "인벤토리를 스캔해 전리품 가치를 합산").
    /// 입력은 호출자가 모은 생존자 가방 + 본부 바닥 아이템. 가젯·열쇠(isLoot=false)는 빠진다.
    /// </summary>
    public sealed class StageSettlementTests
    {
        private static SettlementItem Loot(int itemId, int unitValue)
        {
            return new SettlementItem(itemId, unitValue, true);
        }

        private static SettlementItem Gadget(int itemId, int unitValue)
        {
            return new SettlementItem(itemId, unitValue, false);
        }

        // ---- 보너스 ----

        [Test]
        public void Calculate_AllSpawnedAlive_AppliesSurvivalBonus()
        {
            var items = new List<SettlementItem> { Loot(1, 100) };

            StageSettlement result = StageSettlement.Calculate(items, 3, 3);

            Assert.AreEqual(100, result.BaseTotal);
            Assert.IsTrue(result.BonusApplied);
            Assert.AreEqual(120, result.FinalTotal);
        }

        [Test]
        public void Calculate_SomeoneDied_NoBonus()
        {
            var items = new List<SettlementItem> { Loot(1, 100) };

            StageSettlement result = StageSettlement.Calculate(items, 3, 2);

            Assert.IsFalse(result.BonusApplied);
            Assert.AreEqual(100, result.FinalTotal);
        }

        [Test]
        public void Calculate_ZeroSpawnedPlayers_NoBonus()
        {
            var items = new List<SettlementItem> { Loot(1, 100) };

            StageSettlement result = StageSettlement.Calculate(items, 0, 0);

            Assert.IsFalse(result.BonusApplied);
            Assert.AreEqual(100, result.FinalTotal);
        }

        [Test]
        public void Calculate_AliveMoreThanSpawned_NoBonus()
        {
            // 잘못된 인원 입력은 보너스를 주지 않는다.
            var items = new List<SettlementItem> { Loot(1, 100) };

            StageSettlement result = StageSettlement.Calculate(items, 2, 3);

            Assert.IsFalse(result.BonusApplied);
        }

        [Test]
        public void Calculate_NoItems_ZeroTotalsAndNoRows()
        {
            StageSettlement result = StageSettlement.Calculate(new List<SettlementItem>(), 4, 4);

            Assert.AreEqual(0, result.BaseTotal);
            Assert.AreEqual(0, result.FinalTotal);
            Assert.IsTrue(result.BonusApplied);
            Assert.AreEqual(0, result.RowCount);
        }

        [Test]
        public void Calculate_NullItems_TreatedAsEmpty()
        {
            StageSettlement result = StageSettlement.Calculate(null, 1, 1);

            Assert.AreEqual(0, result.BaseTotal);
            Assert.AreEqual(0, result.RowCount);
        }

        // ---- 반올림 (정수 연산 (base*12+5)/10, 반올림 half-up) ----

        [TestCase(0, 0)]
        [TestCase(1, 1)]
        [TestCase(2, 2)]
        [TestCase(3, 4)]
        [TestCase(5, 6)]
        [TestCase(15, 18)]
        [TestCase(100, 120)]
        public void ApplySurvivalBonus_RoundsHalfUp(int baseTotal, int expected)
        {
            Assert.AreEqual(expected, StageSettlement.ApplySurvivalBonus(baseTotal));
        }

        [Test]
        public void ApplySurvivalBonus_HugeBase_ClampsToIntMax()
        {
            Assert.AreEqual(int.MaxValue, StageSettlement.ApplySurvivalBonus(int.MaxValue));
        }

        [Test]
        public void ApplySurvivalBonus_NegativeBase_IsZero()
        {
            Assert.AreEqual(0, StageSettlement.ApplySurvivalBonus(-10));
        }

        [Test]
        public void Calculate_BonusRounding_MatchesApplySurvivalBonus()
        {
            var items = new List<SettlementItem> { Loot(1, 15) };

            StageSettlement result = StageSettlement.Calculate(items, 1, 1);

            Assert.AreEqual(18, result.FinalTotal);
        }

        // ---- 비전리품·음수 단가 ----

        [Test]
        public void Calculate_NonLootItems_ExcludedFromTotalAndRows()
        {
            var items = new List<SettlementItem> { Gadget(10, 400), Loot(1, 50), Gadget(11, 999) };

            StageSettlement result = StageSettlement.Calculate(items, 2, 1);

            Assert.AreEqual(50, result.BaseTotal);
            Assert.AreEqual(1, result.RowCount);
            Assert.AreEqual(1, result.GetRow(0).ItemId);
        }

        [Test]
        public void Calculate_NegativeUnitValue_CountsAsZero()
        {
            var items = new List<SettlementItem> { Loot(1, -30), Loot(2, 40) };

            StageSettlement result = StageSettlement.Calculate(items, 2, 1);

            Assert.AreEqual(40, result.BaseTotal);
            Assert.AreEqual(2, result.RowCount);
            Assert.AreEqual(0, result.GetRow(0).Value);
            Assert.AreEqual(1, result.GetRow(0).Count);
        }

        [Test]
        public void SettlementItem_NegativeUnitValue_ClampedToZero()
        {
            Assert.AreEqual(0, new SettlementItem(1, -5, true).UnitValue);
        }

        // ---- 같은 아이템 묶기 ----

        [Test]
        public void Calculate_SameItemId_GroupedIntoOneRowInFirstAppearanceOrder()
        {
            var items = new List<SettlementItem> { Loot(3, 10), Loot(1, 20), Loot(3, 10), Loot(2, 5), Loot(1, 20), Loot(3, 10) };

            StageSettlement result = StageSettlement.Calculate(items, 2, 2);

            Assert.AreEqual(3, result.RowCount);
            Assert.AreEqual(new SettlementRow(3, 3, 30), result.GetRow(0));
            Assert.AreEqual(new SettlementRow(1, 2, 40), result.GetRow(1));
            Assert.AreEqual(new SettlementRow(2, 1, 5), result.GetRow(2));
            Assert.AreEqual(75, result.BaseTotal);
        }

        [Test]
        public void Calculate_ExactlyMaxRowsKinds_NoRestRow()
        {
            var items = new List<SettlementItem> { Loot(1, 1), Loot(2, 2), Loot(3, 3), Loot(4, 4) };

            StageSettlement result = StageSettlement.Calculate(items, 1, 0);

            Assert.AreEqual(4, result.RowCount);
            Assert.IsFalse(result.GetRow(3).IsRest);
            Assert.AreEqual(4, result.GetRow(3).ItemId);
        }

        // ---- 줄 수 초과 합침 ----

        [Test]
        public void Calculate_MoreKindsThanMaxRows_LastRowMergesRestAndPreservesTotal()
        {
            var items = new List<SettlementItem>
            {
                Loot(1, 10), Loot(2, 20), Loot(3, 30), Loot(4, 40), Loot(5, 50), Loot(4, 40), Loot(6, 60)
            };

            StageSettlement result = StageSettlement.Calculate(items, 1, 0);

            Assert.AreEqual(StageSettlement.DefaultMaxRows, result.RowCount);
            Assert.AreEqual(new SettlementRow(1, 1, 10), result.GetRow(0));
            Assert.AreEqual(new SettlementRow(2, 1, 20), result.GetRow(1));
            Assert.AreEqual(new SettlementRow(3, 1, 30), result.GetRow(2));

            SettlementRow rest = result.GetRow(3);
            Assert.IsTrue(rest.IsRest);
            Assert.AreEqual(StageSettlement.RestItemId, rest.ItemId);
            Assert.AreEqual(4, rest.Count);           // 4×2 + 5 + 6 = 아이템 4개
            Assert.AreEqual(190, rest.Value);         // 80 + 50 + 60

            int rowSum = 0;
            for (int i = 0; i < result.RowCount; i++)
            {
                rowSum += result.GetRow(i).Value;
            }

            Assert.AreEqual(result.BaseTotal, rowSum);
            Assert.AreEqual(250, result.BaseTotal);
        }

        [Test]
        public void Calculate_CustomMaxRows_RespectsLimit()
        {
            var items = new List<SettlementItem> { Loot(1, 1), Loot(2, 2), Loot(3, 3) };

            StageSettlement result = StageSettlement.Calculate(items, 1, 0, 2);

            Assert.AreEqual(2, result.RowCount);
            Assert.AreEqual(new SettlementRow(1, 1, 1), result.GetRow(0));
            Assert.AreEqual(new SettlementRow(StageSettlement.RestItemId, 2, 5), result.GetRow(1));
        }

        [Test]
        public void Calculate_MaxRowsBelowOne_TreatedAsOneRestRow()
        {
            var items = new List<SettlementItem> { Loot(1, 1), Loot(2, 2) };

            StageSettlement result = StageSettlement.Calculate(items, 1, 0, 0);

            Assert.AreEqual(1, result.RowCount);
            Assert.AreEqual(new SettlementRow(StageSettlement.RestItemId, 2, 3), result.GetRow(0));
        }

        // ---- 오버플로 ----

        [Test]
        public void Calculate_SumExceedsIntMax_ClampsWithoutWrapping()
        {
            var items = new List<SettlementItem> { Loot(1, int.MaxValue), Loot(1, int.MaxValue) };

            StageSettlement result = StageSettlement.Calculate(items, 1, 1);

            Assert.AreEqual(int.MaxValue, result.BaseTotal);
            Assert.AreEqual(int.MaxValue, result.FinalTotal);
            Assert.AreEqual(int.MaxValue, result.GetRow(0).Value);
        }

        // ---- 네트워크 복원용 ----

        [Test]
        public void Constructor_FromNetworkValues_RoundTripsRows()
        {
            StageSettlement original = StageSettlement.Calculate(
                new List<SettlementItem> { Loot(7, 30), Loot(8, 20), Loot(7, 30) }, 2, 2);

            var copy = new SettlementRow[StageSettlement.DefaultMaxRows];
            int copied = original.CopyRowsTo(copy);

            var restored = new StageSettlement(original.BaseTotal, original.BonusApplied, original.FinalTotal, copy, copied);

            Assert.AreEqual(2, copied);
            Assert.AreEqual(original.BaseTotal, restored.BaseTotal);
            Assert.AreEqual(original.FinalTotal, restored.FinalTotal);
            Assert.AreEqual(original.BonusApplied, restored.BonusApplied);
            Assert.AreEqual(original.RowCount, restored.RowCount);
            Assert.AreEqual(new SettlementRow(7, 2, 60), restored.GetRow(0));
            Assert.AreEqual(new SettlementRow(8, 1, 20), restored.GetRow(1));
        }

        [Test]
        public void Rows_ResultIsImmutable_ExternalArrayChangeDoesNotLeak()
        {
            var source = new[] { new SettlementRow(1, 1, 10) };
            var settlement = new StageSettlement(10, false, 10, source, 1);

            source[0] = new SettlementRow(9, 9, 99);

            Assert.AreEqual(new SettlementRow(1, 1, 10), settlement.GetRow(0));
        }
    }
}
