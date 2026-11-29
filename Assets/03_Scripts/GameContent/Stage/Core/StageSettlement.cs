using System;
using System.Collections.Generic;

namespace Pawntom.Stage
{
    /// <summary>정산 입력 한 개(가방 한 칸 또는 본부 바닥 아이템 한 개).</summary>
    public readonly struct SettlementItem
    {
        public readonly int ItemId;

        /// <summary>단가. 음수는 0으로 고정된다.</summary>
        public readonly int UnitValue;

        /// <summary>전리품인가. false(가젯·열쇠)는 정산에서 빠진다.</summary>
        public readonly bool IsLoot;

        public SettlementItem(int itemId, int unitValue, bool isLoot)
        {
            ItemId = itemId;
            UnitValue = unitValue < 0 ? 0 : unitValue;
            IsLoot = isLoot;
        }
    }

    /// <summary>
    /// 정산 창 한 줄. 같은 itemId를 묶은 것이거나, ItemId == <see cref="StageSettlement.RestItemId"/>면 "그 외 N개" 합침 줄.
    /// 세 필드 모두 int라 고정 크기 네트워크 배열로 그대로 옮길 수 있다.
    /// </summary>
    public readonly struct SettlementRow : IEquatable<SettlementRow>
    {
        public readonly int ItemId;

        /// <summary>이 줄에 묶인 아이템 개수(합침 줄이면 남은 아이템 전체 개수).</summary>
        public readonly int Count;

        /// <summary>이 줄의 합계 가치.</summary>
        public readonly int Value;

        public SettlementRow(int itemId, int count, int value)
        {
            ItemId = itemId;
            Count = count;
            Value = value;
        }

        public bool IsRest => ItemId == StageSettlement.RestItemId;

        public bool Equals(SettlementRow other)
        {
            return ItemId == other.ItemId && Count == other.Count && Value == other.Value;
        }

        public override bool Equals(object obj)
        {
            return obj is SettlementRow other && Equals(other);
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
            return "SettlementRow(id=" + ItemId + ", count=" + Count + ", value=" + Value + ")";
        }
    }

    /// <summary>
    /// 탈출 정산 결과(엔진 비의존, 불변). GAME_DESIGN §2 "전리품 가치 정산 + 전원 생존 보너스 x1.2", §3.6, §3.7.
    /// 호출자가 생존자 가방 + 본부 구역 바닥 아이템을 모아 <see cref="Calculate"/>에 넘긴다.
    /// 보너스 반올림은 정수 연산 (base*12+5)/10 — 0.5 올림 — 하나로 고정한다.
    /// </summary>
    public sealed class StageSettlement
    {
        /// <summary>"그 외 N개" 합침 줄의 itemId.</summary>
        public const int RestItemId = -1;

        /// <summary>정산 창 기본 줄 수(튜토리얼 정산 창과 같다).</summary>
        public const int DefaultMaxRows = 4;

        private readonly SettlementRow[] _rows;
        private readonly IReadOnlyList<SettlementRow> _readOnlyRows;

        public int BaseTotal { get; }

        public bool BonusApplied { get; }

        public int FinalTotal { get; }

        public int RowCount => _rows.Length;

        /// <summary>읽기 전용 줄 목록(첫 등장 순서, 합침 줄은 마지막).</summary>
        public IReadOnlyList<SettlementRow> Rows => _readOnlyRows;

        /// <summary>
        /// 이미 계산된 값으로 만든다(네트워크로 받은 값을 클라이언트에서 복원할 때).
        /// rows의 앞 rowCount개를 복사한다.
        /// </summary>
        public StageSettlement(int baseTotal, bool bonusApplied, int finalTotal, IReadOnlyList<SettlementRow> rows, int rowCount)
        {
            BaseTotal = baseTotal;
            BonusApplied = bonusApplied;
            FinalTotal = finalTotal;

            int available = rows != null ? rows.Count : 0;
            int count = rowCount < 0 ? 0 : (rowCount > available ? available : rowCount);
            _rows = new SettlementRow[count];

            for (int i = 0; i < count; i++)
            {
                _rows[i] = rows[i];
            }

            _readOnlyRows = Array.AsReadOnly(_rows);
        }

        public SettlementRow GetRow(int index)
        {
            return _rows[index];
        }

        /// <summary>줄을 destination 앞부분에 복사하고 복사한 개수를 돌려준다(destination이 짧으면 그만큼만).</summary>
        public int CopyRowsTo(SettlementRow[] destination)
        {
            if (destination == null)
            {
                return 0;
            }

            int count = _rows.Length < destination.Length ? _rows.Length : destination.Length;
            Array.Copy(_rows, destination, count);
            return count;
        }

        /// <summary>스폰된 인원이 1명 이상이고 전원 살아 있으면 생존 보너스 대상.</summary>
        public static bool IsSurvivalBonus(int spawnedPlayers, int alivePlayers)
        {
            return spawnedPlayers > 0 && alivePlayers == spawnedPlayers;
        }

        /// <summary>x1.2를 정수로 적용한다: (base*12+5)/10, int 범위로 고정. 음수는 0.</summary>
        public static int ApplySurvivalBonus(int baseTotal)
        {
            if (baseTotal <= 0)
            {
                return 0;
            }

            long bonus = ((long)baseTotal * 12L + 5L) / 10L;
            return ClampToInt(bonus);
        }

        /// <summary>
        /// 정산한다. isLoot=false는 합산·목록에서 빠진다. 같은 itemId는 첫 등장 순서로 한 줄에 묶고,
        /// 종류가 maxRows를 넘으면 마지막 줄을 합침 줄(itemId=-1)로 만들어 합계가 빠지지 않게 한다.
        /// </summary>
        /// <param name="items">생존자 가방 + 본부 바닥 아이템. null이면 빈 목록.</param>
        /// <param name="spawnedPlayers">스폰된 플레이어 수.</param>
        /// <param name="alivePlayers">생존자 수.</param>
        /// <param name="maxRows">표시 줄 수 상한. 1 미만이면 1.</param>
        public static StageSettlement Calculate(IReadOnlyList<SettlementItem> items, int spawnedPlayers, int alivePlayers, int maxRows = DefaultMaxRows)
        {
            if (maxRows < 1)
            {
                maxRows = 1;
            }

            int itemCount = items != null ? items.Count : 0;

            // 종류별 집계(첫 등장 순서). 입력은 많아야 수십 개라 선형 탐색으로 충분하다.
            var kindIds = new List<int>(8);
            var kindCounts = new List<int>(8);
            var kindValues = new List<long>(8);
            long baseTotal = 0;

            for (int i = 0; i < itemCount; i++)
            {
                SettlementItem item = items[i];

                if (!item.IsLoot)
                {
                    continue;
                }

                int unitValue = item.UnitValue < 0 ? 0 : item.UnitValue;
                baseTotal += unitValue;

                int kind = kindIds.IndexOf(item.ItemId);

                if (kind < 0)
                {
                    kindIds.Add(item.ItemId);
                    kindCounts.Add(1);
                    kindValues.Add(unitValue);
                }
                else
                {
                    kindCounts[kind]++;
                    kindValues[kind] += unitValue;
                }
            }

            int kinds = kindIds.Count;
            bool merge = kinds > maxRows;
            int plainRows = merge ? maxRows - 1 : kinds;
            var rows = new SettlementRow[merge ? maxRows : kinds];

            for (int k = 0; k < plainRows; k++)
            {
                rows[k] = new SettlementRow(kindIds[k], kindCounts[k], ClampToInt(kindValues[k]));
            }

            if (merge)
            {
                int restCount = 0;
                long restValue = 0;

                for (int k = plainRows; k < kinds; k++)
                {
                    restCount += kindCounts[k];
                    restValue += kindValues[k];
                }

                rows[plainRows] = new SettlementRow(RestItemId, restCount, ClampToInt(restValue));
            }

            int baseClamped = ClampToInt(baseTotal);
            bool bonus = IsSurvivalBonus(spawnedPlayers, alivePlayers);
            int finalTotal = bonus ? ApplySurvivalBonus(baseClamped) : baseClamped;

            return new StageSettlement(baseClamped, bonus, finalTotal, rows, rows.Length);
        }

        private static int ClampToInt(long value)
        {
            if (value > int.MaxValue)
            {
                return int.MaxValue;
            }

            return value < 0 ? 0 : (int)value;
        }
    }
}
