namespace Pawntom.Stage
{
    /// <summary>스테이지 결과. 네트워크에 byte/int로 저장하므로 값을 바꾸지 않는다.</summary>
    public enum StageOutcome
    {
        None = 0,
        Success = 1,
        Failure = 2
    }

    /// <summary>
    /// 스테이지 종료 판정(엔진 비의존). GAME_DESIGN §3.7 종료 판정 표.
    /// 출발 확정(캣닢 소지자 탈출 + 탈출 수단 가동) = 성공, 스폰된 인원이 전원 사망 = 실패.
    /// 한 번 정해진 결과는 이후 관찰로 바뀌지 않는다. 같은 틱에 둘 다 참이면 성공이 우선한다.
    /// </summary>
    public static class StageOutcomeRule
    {
        /// <param name="current">지금 저장된 결과. None이 아니면 그대로 돌려준다.</param>
        /// <param name="departureCleared">출발이 확정됐다(탈출 수단 가동 완료).</param>
        /// <param name="spawnedPlayers">이번 스테이지에 스폰된 플레이어 수. 0이면 실패 판정을 하지 않는다.</param>
        /// <param name="alivePlayers">살아 있는 플레이어 수. 0 이하면 전원 사망으로 본다.</param>
        public static StageOutcome Evaluate(StageOutcome current, bool departureCleared, int spawnedPlayers, int alivePlayers)
        {
            if (IsDecided(current))
            {
                return current;
            }

            if (departureCleared)
            {
                return StageOutcome.Success;
            }

            if (spawnedPlayers > 0 && alivePlayers <= 0)
            {
                return StageOutcome.Failure;
            }

            return StageOutcome.None;
        }

        /// <summary>결과가 이미 정해졌는가(None이 아닌 모든 값).</summary>
        public static bool IsDecided(StageOutcome outcome)
        {
            return outcome != StageOutcome.None;
        }
    }
}
