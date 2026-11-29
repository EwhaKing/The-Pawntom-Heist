namespace Pawntom.Network
{
    /// <summary>
    /// 호스트가 줍기 요청자에게 돌려주는 결과. RPC 로 int 를 주고받으므로 값을 바꾸지 않는다(끝에만 추가).
    /// 문구는 UI 가 정한다(토스트).
    /// </summary>
    public enum PickupFeedback : byte
    {
        Accepted = 0,

        /// <summary>요청자 플레이어 구성(PlayerData·InventoryManager)이 없다.</summary>
        MissingComponents = 1,

        /// <summary>호스트가 요청자를 사망으로 본다.</summary>
        RequesterDead = 2,

        /// <summary>요청한 아이템이 호스트에 없다(이미 사라짐).</summary>
        ItemNotFound = 3,

        /// <summary>다른 사람이 먼저 주웠거나 줍을 수 없는 오브젝트다.</summary>
        ItemUnavailable = 4,

        /// <summary>너무 멀다.</summary>
        OutOfRange = 5,

        /// <summary>앞에 장애물이 있다.</summary>
        Blocked = 6,

        /// <summary>가방에 빈 칸이 없다.</summary>
        InventoryFull = 7,

        /// <summary>그 밖의 이유로 가방에 넣지 못했다(아이템 등록 누락 등).</summary>
        AddFailed = 8,
    }

    public static class PickupFeedbackRule
    {
        public static bool IsRejection(PickupFeedback feedback)
        {
            return feedback != PickupFeedback.Accepted;
        }

        /// <summary>가방 추가가 실패했을 때 사유: 빈 칸이 없으면 가득 참, 있으면 그 밖의 실패.</summary>
        public static PickupFeedback ResolveAddFailure(bool hasEmptySlot)
        {
            return hasEmptySlot ? PickupFeedback.AddFailed : PickupFeedback.InventoryFull;
        }

        /// <summary>RPC 로 받은 int 를 결과로. 모르는 값은 <see cref="PickupFeedback.AddFailed"/>(거절로 취급).</summary>
        public static PickupFeedback FromWire(int raw)
        {
            if (raw < (int)PickupFeedback.Accepted || raw > (int)PickupFeedback.AddFailed)
            {
                return PickupFeedback.AddFailed;
            }

            return (PickupFeedback)raw;
        }
    }
}
