namespace Pawntom.Network
{
    /// <summary>
    /// 판정 순간의 인원 집계. 호스트가 PlayerData.ActivePlayers(지금 세션에 스폰된 아바타, 나간 사람 제외)를 돌며 채운다.
    /// 결과는 StageOutcomeRule.Evaluate·StageSettlement.Calculate 의 인원 입력이 된다.
    /// </summary>
    public struct StageHeadcount
    {
        public int Spawned;
        public int Alive;

        public void Add(bool isDead)
        {
            Spawned++;

            if (!isDead)
            {
                Alive++;
            }
        }
    }
}
