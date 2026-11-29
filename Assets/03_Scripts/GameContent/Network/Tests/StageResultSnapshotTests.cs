#if UNITY_INCLUDE_TESTS
using NUnit.Framework;

namespace Pawntom.Network.Tests
{
    /// <summary>
    /// 스테이지 결과 스냅샷 — 호스트가 [Networked] 고정 칸에 쓰고 모든 피어가 같은 값으로 복원한다.
    /// GAME_DESIGN §2(정산 + 전원 생존 x1.2), §3.7(성공 / 작전 실패 = 전원 사망, 실패 시 정산 파괴).
    /// </summary>
    public class StageResultSnapshotTests
    {
        private static StageResultSnapshot SampleSuccess()
        {
            var rows = new[]
            {
                new StageResultRow(1, 1, 500),
                new StageResultRow(7, 2, 200),
                new StageResultRow(StageResultRow.RestItemId, 3, 90),
            };

            return new StageResultSnapshot(StageResultOutcome.Success, 790, 948, true, 4, 4, rows, rows.Length);
        }

        [TestCase(StageResultOutcome.None, 0)]
        [TestCase(StageResultOutcome.Success, 1)]
        [TestCase(StageResultOutcome.Failure, 2)]
        public void Outcome_WireValue_MatchesStageOutcome(StageResultOutcome outcome, int expected)
        {
            // Pawntom.Stage.StageOutcome 과 같은 숫자여야 RuleManager 가 그대로 옮길 수 있다.
            Assert.AreEqual(expected, (int)outcome);
        }

        [TestCase(0, StageResultOutcome.None)]
        [TestCase(1, StageResultOutcome.Success)]
        [TestCase(2, StageResultOutcome.Failure)]
        [TestCase(3, StageResultOutcome.None)]
        [TestCase(-1, StageResultOutcome.None)]
        public void ToOutcome_RawValue_MapsKnownValuesOnly(int raw, StageResultOutcome expected)
        {
            Assert.AreEqual(expected, StageResultSnapshot.ToOutcome(raw));
        }

        [Test]
        public void Default_IsNotDecided()
        {
            Assert.IsFalse(default(StageResultSnapshot).IsDecided);
        }

        [Test]
        public void Failure_HasZeroSettlement()
        {
            // 작전 실패: 서브 루팅·정산 완료분 모두 파괴(§3.7).
            StageResultSnapshot failure = StageResultSnapshot.Failure(3, 0);

            Assert.AreEqual(0, failure.FinalTotal + failure.BaseTotal + failure.RowCount);
        }

        [Test]
        public void Failure_KeepsHeadcount()
        {
            StageResultSnapshot failure = StageResultSnapshot.Failure(3, 0);

            Assert.AreEqual(3, failure.SpawnedPlayers);
        }

        [Test]
        public void Failure_HasNoBonus()
        {
            Assert.IsFalse(StageResultSnapshot.Failure(2, 0).BonusApplied);
        }

        [Test]
        public void Constructor_MoreThanMaxRows_ClampsRowCount()
        {
            var rows = new StageResultRow[6];

            for (int i = 0; i < rows.Length; i++)
            {
                rows[i] = new StageResultRow(i + 1, 1, 10);
            }

            var snapshot = new StageResultSnapshot(StageResultOutcome.Success, 60, 60, false, 2, 1, rows, rows.Length);

            Assert.AreEqual(StageResultSnapshot.MaxRows, snapshot.RowCount);
        }

        [Test]
        public void Constructor_RowCountBeyondArray_ClampsToArray()
        {
            var rows = new[] { new StageResultRow(1, 1, 10) };

            var snapshot = new StageResultSnapshot(StageResultOutcome.Success, 10, 10, false, 1, 1, rows, 3);

            Assert.AreEqual(1, snapshot.RowCount);
        }

        [Test]
        public void Constructor_NullRows_HasNoRows()
        {
            var snapshot = new StageResultSnapshot(StageResultOutcome.Success, 0, 0, false, 1, 1, null, 2);

            Assert.AreEqual(0, snapshot.RowCount);
        }

        [Test]
        public void Constructor_NegativeTotals_ClampToZero()
        {
            var snapshot = new StageResultSnapshot(StageResultOutcome.Success, -5, -9, false, 1, 1, null, 0);

            Assert.AreEqual(0, snapshot.BaseTotal + snapshot.FinalTotal);
        }

        [Test]
        public void GetRow_ReturnsRowInOrder()
        {
            Assert.AreEqual(new StageResultRow(7, 2, 200), SampleSuccess().GetRow(1));
        }

        [Test]
        public void GetRow_OutOfRange_Throws()
        {
            Assert.Throws<System.ArgumentOutOfRangeException>(() => SampleSuccess().GetRow(3));
        }

        [Test]
        public void Row_RestItemId_IsRest()
        {
            Assert.IsTrue(SampleSuccess().GetRow(2).IsRest);
        }

        [Test]
        public void PackThenUnpack_RoundTripsEveryField()
        {
            StageResultSnapshot original = SampleSuccess();
            var packed = new int[StageResultSnapshot.PackedRowsLength];
            original.PackRowsTo(packed);

            StageResultSnapshot restored = StageResultSnapshot.FromPacked(
                (int)original.Outcome, original.BaseTotal, original.FinalTotal, original.BonusApplied,
                original.SpawnedPlayers, original.AlivePlayers, original.RowCount, packed);

            Assert.AreEqual(original, restored);
        }

        [Test]
        public void PackRowsTo_UnusedRows_AreZero()
        {
            var packed = new int[StageResultSnapshot.PackedRowsLength];

            for (int i = 0; i < packed.Length; i++)
            {
                packed[i] = 99;
            }

            SampleSuccess().PackRowsTo(packed);

            // 4번째 줄(인덱스 9~11)은 쓰지 않았다 — 이전 값이 남지 않는다.
            Assert.AreEqual(0, packed[9] + packed[10] + packed[11]);
        }

        [Test]
        public void PackRowsTo_ShortBuffer_Throws()
        {
            Assert.Throws<System.ArgumentException>(() => SampleSuccess().PackRowsTo(new int[3]));
        }

        [Test]
        public void FromPacked_RowCountOverMax_Clamps()
        {
            var packed = new int[StageResultSnapshot.PackedRowsLength];

            StageResultSnapshot restored = StageResultSnapshot.FromPacked(1, 0, 0, false, 1, 1, 9, packed);

            Assert.AreEqual(StageResultSnapshot.MaxRows, restored.RowCount);
        }

        [Test]
        public void FromPacked_NullBuffer_HasNoRows()
        {
            StageResultSnapshot restored = StageResultSnapshot.FromPacked(1, 10, 10, false, 1, 1, 2, null);

            Assert.AreEqual(0, restored.RowCount);
        }

        [Test]
        public void Equals_DifferentRow_IsFalse()
        {
            var rows = new[]
            {
                new StageResultRow(1, 1, 500),
                new StageResultRow(7, 2, 201),
                new StageResultRow(StageResultRow.RestItemId, 3, 90),
            };
            var other = new StageResultSnapshot(StageResultOutcome.Success, 790, 948, true, 4, 4, rows, rows.Length);

            Assert.AreNotEqual(SampleSuccess(), other);
        }
    }
}
#endif
