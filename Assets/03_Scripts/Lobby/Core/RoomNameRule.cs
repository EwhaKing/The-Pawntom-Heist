namespace Pawntom.Lobby
{
    /// <summary>
    /// 방을 만들 때 쓰는 이름의 순서.
    ///
    /// 게임을 시작한 방은 새 참가를 막으려고 닫는다. 그 방이 서버에 남아 있는 동안(다른 팀이 게임 중이거나,
    /// 로딩 도중 게임이 꺼져 정리되지 않은 경우) 같은 이름으로는 새 방을 만들 수 없으므로 다음 이름으로 넘어간다.
    /// </summary>
    public static class RoomNameRule
    {
        /// <summary>이어서 써 볼 이름의 수. 동시에 게임 중일 수 있는 팀 수보다 넉넉하게 둔다.</summary>
        public const int MaxRooms = 10;

        /// <summary>index번째로 써 볼 이름. 0이면 원래 이름, 그다음은 "이름_2", "이름_3" …</summary>
        public static string NameAt(string baseName, int index)
        {
            return index <= 0 ? baseName : baseName + "_" + (index + 1);
        }

        /// <summary>index번째 이름이 닫힌 방에 막혔을 때 더 써 볼 이름이 남아 있는가.</summary>
        public static bool HasNext(int index)
        {
            return index + 1 < MaxRooms;
        }
    }
}
