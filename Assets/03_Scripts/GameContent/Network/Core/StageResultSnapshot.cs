using System;

namespace Pawntom.Network
{
    /// <summary>
    /// 스테이지 결과. 숫자는 Pawntom.Stage.StageOutcome 과 같다(None=0, Success=1, Failure=2) — 네트워크에 int 로 저장하므로 바꾸지 않는다.
    /// Pawntom.Network 는 Pawntom.Stage 를 참조하지 않아 같은 값을 따로 둔다.
    /// </summary>
    public enum StageResultOutcome : byte
    {
        None = 0,
        Success = 1,
        Failure = 2
    }

    /// <summary>
    /// 결과 창 정산 한 줄. ItemId 만 담는다 — 이름·아이콘은 UI 가 ItemDatabase 로 찾는다.
    /// ItemId == <see cref="RestItemId"/>(-1)이면 "그 외 N개" 합침 줄이다(StageSettlement.RestItemId 와 같은 값).
    /// </summary>
    public readonly struct StageResultRow : IEquatable<StageResultRow>
    {
        public const int RestItemId = -1;

        /// <summary>고정 네트워크 배열에서 한 줄이 차지하는 int 칸 수(ItemId, Count, Value).</summary>
        public const int PackedStride = 3;

        public readonly int ItemId;

        /// <summary>이 줄에 묶인 아이템 개수.</summary>
        public readonly int Count;

        /// <summary>이 줄의 합계 가치(판매가 합).</summary>
        public readonly int Value;

        public StageResultRow(int itemId, int count, int value)
        {
            ItemId = itemId;
            Count = count;
            Value = value;
        }

        public bool IsRest => ItemId == RestItemId;

        public bool Equals(StageResultRow other)
        {
            return ItemId == other.ItemId && Count == other.Count && Value == other.Value;
        }

        public override bool Equals(object obj)
        {
            return obj is StageResultRow other && Equals(other);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = ItemId;
                hash = (hash * 397) ^ Count;
                hash = (hash * 397) ^ Value;
                return hash;
            }
        }

        public override string ToString()
        {
            return "StageResultRow(id=" + ItemId + ", count=" + Count + ", value=" + Value + ")";
        }
    }

    /// <summary>
    /// 호스트가 한 번 정한 스테이지 결과(불변 값 타입, 힙 할당 없음). GAME_DESIGN §2·§3.7.
    /// <para>
    /// 호스트는 이 값을 RuleManager 의 [Networked] 칸(결과·합계·인원 + 고정 int 배열 <see cref="PackedRowsLength"/>칸)에 쓰고,
    /// 각 피어는 같은 칸에서 <see cref="FromPacked"/> 로 복원한다. 실패면 정산은 0 이다(전리품 파괴).
    /// </para>
    /// </summary>
    public readonly struct StageResultSnapshot : IEquatable<StageResultSnapshot>
    {
        /// <summary>결과 창 정산 줄 수 상한(StageSettlement.DefaultMaxRows 와 같다).</summary>
        public const int MaxRows = 4;

        /// <summary>줄 고정 배열 길이: MaxRows × (ItemId, Count, Value).</summary>
        public const int PackedRowsLength = MaxRows * StageResultRow.PackedStride;

        public readonly StageResultOutcome Outcome;

        /// <summary>보너스 전 전리품 가치 합.</summary>
        public readonly int BaseTotal;

        /// <summary>최종 환전액(전원 생존이면 x1.2 적용). 실패면 0.</summary>
        public readonly int FinalTotal;

        /// <summary>전원 생존 보너스(x1.2)가 적용됐는가.</summary>
        public readonly bool BonusApplied;

        /// <summary>판정 순간 세션에 스폰돼 있던 플레이어 수(나간 사람 제외).</summary>
        public readonly int SpawnedPlayers;

        /// <summary>판정 순간 살아 있던 플레이어 수.</summary>
        public readonly int AlivePlayers;

        /// <summary>정산 줄 수(0~<see cref="MaxRows"/>).</summary>
        public readonly int RowCount;

        private readonly StageResultRow _row0;
        private readonly StageResultRow _row1;
        private readonly StageResultRow _row2;
        private readonly StageResultRow _row3;

        /// <param name="rows">정산 줄. null 이면 줄 없음. 앞 rowCount개(최대 <see cref="MaxRows"/>)만 쓴다.</param>
        public StageResultSnapshot(
            StageResultOutcome outcome,
            int baseTotal,
            int finalTotal,
            bool bonusApplied,
            int spawnedPlayers,
            int alivePlayers,
            StageResultRow[] rows,
            int rowCount)
        {
            int available = rows != null ? rows.Length : 0;
            int count = ClampRowCount(rowCount, available);

            Outcome = outcome;
            BaseTotal = baseTotal < 0 ? 0 : baseTotal;
            FinalTotal = finalTotal < 0 ? 0 : finalTotal;
            BonusApplied = bonusApplied;
            SpawnedPlayers = spawnedPlayers < 0 ? 0 : spawnedPlayers;
            AlivePlayers = alivePlayers < 0 ? 0 : alivePlayers;
            RowCount = count;
            _row0 = count > 0 ? rows[0] : default;
            _row1 = count > 1 ? rows[1] : default;
            _row2 = count > 2 ? rows[2] : default;
            _row3 = count > 3 ? rows[3] : default;
        }

        private StageResultSnapshot(
            StageResultOutcome outcome,
            int baseTotal,
            int finalTotal,
            bool bonusApplied,
            int spawnedPlayers,
            int alivePlayers,
            int rowCount,
            StageResultRow row0,
            StageResultRow row1,
            StageResultRow row2,
            StageResultRow row3)
        {
            Outcome = outcome;
            BaseTotal = baseTotal < 0 ? 0 : baseTotal;
            FinalTotal = finalTotal < 0 ? 0 : finalTotal;
            BonusApplied = bonusApplied;
            SpawnedPlayers = spawnedPlayers < 0 ? 0 : spawnedPlayers;
            AlivePlayers = alivePlayers < 0 ? 0 : alivePlayers;
            RowCount = rowCount;
            _row0 = rowCount > 0 ? row0 : default;
            _row1 = rowCount > 1 ? row1 : default;
            _row2 = rowCount > 2 ? row2 : default;
            _row3 = rowCount > 3 ? row3 : default;
        }

        /// <summary>결과가 정해졌는가(None 이 아님).</summary>
        public bool IsDecided => Outcome != StageResultOutcome.None;

        public bool IsSuccess => Outcome == StageResultOutcome.Success;

        public bool IsFailure => Outcome == StageResultOutcome.Failure;

        /// <summary>작전 실패(전원 사망). 정산은 0 — 서브 루팅·캣닢·정산 완료분 모두 파괴(§3.7).</summary>
        public static StageResultSnapshot Failure(int spawnedPlayers, int alivePlayers)
        {
            return new StageResultSnapshot(StageResultOutcome.Failure, 0, 0, false, spawnedPlayers, alivePlayers, null, 0);
        }

        /// <summary>네트워크에 저장된 int 를 결과로. 모르는 값은 None.</summary>
        public static StageResultOutcome ToOutcome(int raw)
        {
            switch (raw)
            {
                case (int)StageResultOutcome.Success:
                    return StageResultOutcome.Success;
                case (int)StageResultOutcome.Failure:
                    return StageResultOutcome.Failure;
                default:
                    return StageResultOutcome.None;
            }
        }

        public StageResultRow GetRow(int index)
        {
            if (index < 0 || index >= RowCount)
            {
                throw new ArgumentOutOfRangeException(nameof(index), index, "RowCount=" + RowCount);
            }

            switch (index)
            {
                case 0:
                    return _row0;
                case 1:
                    return _row1;
                case 2:
                    return _row2;
                default:
                    return _row3;
            }
        }

        /// <summary>
        /// 줄을 destination 앞 <see cref="PackedRowsLength"/>칸에 (ItemId, Count, Value) 순으로 쓴다. 안 쓰는 줄은 0.
        /// 반환값은 RowCount.
        /// </summary>
        public int PackRowsTo(int[] destination)
        {
            if (destination == null || destination.Length < PackedRowsLength)
            {
                throw new ArgumentException("destination 길이는 " + PackedRowsLength + " 이상이어야 합니다.", nameof(destination));
            }

            for (int row = 0; row < MaxRows; row++)
            {
                StageResultRow value = row < RowCount ? GetRow(row) : default;
                int offset = row * StageResultRow.PackedStride;
                destination[offset] = value.ItemId;
                destination[offset + 1] = value.Count;
                destination[offset + 2] = value.Value;
            }

            return RowCount;
        }

        /// <summary>네트워크 칸에서 복원한다. packed 가 null 이거나 짧으면 읽을 수 있는 줄까지만.</summary>
        public static StageResultSnapshot FromPacked(
            int outcomeRaw,
            int baseTotal,
            int finalTotal,
            bool bonusApplied,
            int spawnedPlayers,
            int alivePlayers,
            int rowCount,
            int[] packed)
        {
            int availableRows = packed != null ? packed.Length / StageResultRow.PackedStride : 0;
            int count = ClampRowCount(rowCount, availableRows);

            return new StageResultSnapshot(
                ToOutcome(outcomeRaw),
                baseTotal,
                finalTotal,
                bonusApplied,
                spawnedPlayers,
                alivePlayers,
                count,
                ReadRow(packed, 0, count),
                ReadRow(packed, 1, count),
                ReadRow(packed, 2, count),
                ReadRow(packed, 3, count));
        }

        public bool Equals(StageResultSnapshot other)
        {
            if (Outcome != other.Outcome || BaseTotal != other.BaseTotal || FinalTotal != other.FinalTotal ||
                BonusApplied != other.BonusApplied || SpawnedPlayers != other.SpawnedPlayers ||
                AlivePlayers != other.AlivePlayers || RowCount != other.RowCount)
            {
                return false;
            }

            for (int i = 0; i < RowCount; i++)
            {
                if (!GetRow(i).Equals(other.GetRow(i)))
                {
                    return false;
                }
            }

            return true;
        }

        public override bool Equals(object obj)
        {
            return obj is StageResultSnapshot other && Equals(other);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = (int)Outcome;
                hash = (hash * 397) ^ BaseTotal;
                hash = (hash * 397) ^ FinalTotal;
                hash = (hash * 397) ^ (BonusApplied ? 1 : 0);
                hash = (hash * 397) ^ SpawnedPlayers;
                hash = (hash * 397) ^ AlivePlayers;
                hash = (hash * 397) ^ RowCount;
                return hash;
            }
        }

        public override string ToString()
        {
            return "StageResultSnapshot(" + Outcome + ", base=" + BaseTotal + ", final=" + FinalTotal +
                   ", bonus=" + BonusApplied + ", alive=" + AlivePlayers + "/" + SpawnedPlayers + ", rows=" + RowCount + ")";
        }

        private static int ClampRowCount(int rowCount, int available)
        {
            int count = rowCount < 0 ? 0 : rowCount;

            if (count > available)
            {
                count = available;
            }

            return count > MaxRows ? MaxRows : count;
        }

        private static StageResultRow ReadRow(int[] packed, int row, int count)
        {
            if (row >= count)
            {
                return default;
            }

            int offset = row * StageResultRow.PackedStride;
            return new StageResultRow(packed[offset], packed[offset + 1], packed[offset + 2]);
        }
    }
}
