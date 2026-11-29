namespace Pawntom.Network
{
    /// <summary>정산 대상 판정. 훔칠 수 있는 전리품 또는 전설의 캣닢만 환전한다 — 가젯·열쇠는 제외(§3.6, §3.7).</summary>
    public static class StageLootRule
    {
        /// <param name="isStealable">ItemData.itemType == ItemType.stealable.</param>
        /// <param name="itemId">아이템 Id.</param>
        /// <param name="exitItemId">탈출 아이템(캣닢) Id. 0 이하(빈 슬롯 값)면 설정 없음으로 본다.</param>
        public static bool IsLoot(bool isStealable, int itemId, int exitItemId)
        {
            return isStealable || (exitItemId > 0 && itemId == exitItemId);
        }
    }
}
