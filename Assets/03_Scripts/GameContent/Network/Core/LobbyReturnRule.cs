namespace Pawntom.Network
{
    /// <summary>결과 뒤 "로비로" 요청에 대한 이 피어의 할 일.</summary>
    public enum LobbyReturnAction : byte
    {
        /// <summary>결과 전이거나 이미 나가는 중 — 아무것도 하지 않는다.</summary>
        Ignore = 0,

        /// <summary>클라이언트: 자기 세션만 정상 종료한다.</summary>
        LeaveSelf = 1,

        /// <summary>호스트: 클라이언트 전원에게 정상 종료를 알린 뒤, 통지가 나갈 시간을 두고 자기도 나간다.</summary>
        NotifyClientsThenLeave = 2,
    }

    /// <summary>
    /// 스테이지 결과 뒤 로비 복귀 판정(엔진 비의존). 실제 종료는 NetworkManager 의 단일 정리 경로(LeaveSessionAsync)가 한다.
    /// 방을 유지한 채 대기실로 돌아가는 흐름은 없다 — 모두 세션을 끝내고 로컬 로비 씬으로 간다.
    /// </summary>
    public static class LobbyReturnRule
    {
        /// <summary>호스트가 통지 RPC 를 보낸 뒤 자기 세션을 끝내기까지의 기본 지연(초, 비배율 시간).</summary>
        public const float DefaultHostLeaveDelaySeconds = 0.75f;

        public const float MinHostLeaveDelaySeconds = 0.2f;

        public const float MaxHostLeaveDelaySeconds = 3f;

        /// <param name="resultDecided">이 스테이지의 결과가 정해졌다.</param>
        /// <param name="alreadyLeaving">이 피어가 이미 복귀를 시작했다(중복 호출).</param>
        /// <param name="isHost">이 피어가 상태 권한(호스트)이다.</param>
        public static LobbyReturnAction OnRequest(bool resultDecided, bool alreadyLeaving, bool isHost)
        {
            if (!resultDecided || alreadyLeaving)
            {
                return LobbyReturnAction.Ignore;
            }

            return isHost ? LobbyReturnAction.NotifyClientsThenLeave : LobbyReturnAction.LeaveSelf;
        }

        /// <summary>호스트의 "작전 종료" 통지를 받은 피어가 나가야 하는가. 호스트 자신(RpcTargets.All 로컬 실행)은 제외.</summary>
        public static bool ShouldLeaveOnHostNotice(bool alreadyLeaving, bool isHost)
        {
            return !alreadyLeaving && !isHost;
        }

        public static float ClampHostLeaveDelay(float seconds)
        {
            if (seconds < MinHostLeaveDelaySeconds)
            {
                return MinHostLeaveDelaySeconds;
            }

            return seconds > MaxHostLeaveDelaySeconds ? MaxHostLeaveDelaySeconds : seconds;
        }
    }
}
