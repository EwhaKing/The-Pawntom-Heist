namespace Pawntom.Network
{
    /// <summary>격벽 요청 종류. 값을 바꾸지 않는다 — RPC 가 숫자로 주고받는다.</summary>
    public enum WallCommand : byte
    {
        /// <summary>본부: 해킹 성공 → 해금(Locked → Unlocked).</summary>
        Unlock = 0,

        /// <summary>현장: 해금된 격벽 열기(Unlocked → Open, 자동 닫힘 예약).</summary>
        FieldOpen = 1,

        /// <summary>본부: 해금된 격벽 수동 열기.</summary>
        RemoteOpen = 2,

        /// <summary>본부: 열린 격벽 즉시 닫기.</summary>
        RemoteClose = 3,
    }

    /// <summary>
    /// GAME_DESIGN §3.4 격벽 상태 머신의 요청 판정. 브루투스가 부순 격벽(Destroyed)은 어떤 요청도 받지 않는다.
    /// </summary>
    public static class WallCommandRule
    {
        /// <summary>현장 명령이면 "문 근처", 아니면 "단말기 앞"이 위치 조건이다.</summary>
        public static bool IsField(WallCommand command)
        {
            return command == WallCommand.FieldOpen;
        }

        public static RequestVerdict CheckTransition(
            WallCommand command, bool unlocked, bool open, bool fieldOpenAllowed, bool broken = false)
        {
            if (broken)
            {
                return RequestVerdict.Destroyed;
            }

            switch (command)
            {
                case WallCommand.Unlock:
                    return unlocked ? RequestVerdict.AlreadyApplied : RequestVerdict.Accepted;

                case WallCommand.FieldOpen:
                    if (!fieldOpenAllowed)
                    {
                        return RequestVerdict.Disabled;
                    }

                    if (!unlocked)
                    {
                        return RequestVerdict.Locked;
                    }

                    return open ? RequestVerdict.AlreadyApplied : RequestVerdict.Accepted;

                case WallCommand.RemoteOpen:
                    if (!unlocked)
                    {
                        return RequestVerdict.Locked;
                    }

                    return open ? RequestVerdict.AlreadyApplied : RequestVerdict.Accepted;

                case WallCommand.RemoteClose:
                    // 닫기는 잠김 여부와 무관하게 열려 있기만 하면 된다(체크포인트 복원으로 잠긴 채 열린 경우 포함).
                    return open ? RequestVerdict.Accepted : RequestVerdict.AlreadyApplied;

                default:
                    return RequestVerdict.Disabled;
            }
        }

        public static RequestVerdict Evaluate(
            WallCommand command, bool unlocked, bool open, bool fieldOpenAllowed, in RequesterFacts requester, bool broken = false)
        {
            return HostRequestRule.Combine(requester,
                CheckTransition(command, unlocked, open, fieldOpenAllowed, broken),
                IsField(command) ? RequestVerdict.OutOfRange : RequestVerdict.NotAtTerminal);
        }

        /// <summary>
        /// 거부된 요청을 요청한 플레이어에게 보여 줄 문구. 알릴 필요가 없는 거부면 null —
        /// 연타(쿨다운)·엇갈린 중복 요청(이미 그 상태)은 결과가 곧 화면에 보이고,
        /// 요청자 무효·사망은 조작 UI 자체가 막혀 있어 알려도 볼 사람이 없다.
        /// </summary>
        public static string RejectMessage(WallCommand command, RequestVerdict verdict)
        {
            switch (verdict)
            {
                case RequestVerdict.Locked:
                    return IsField(command)
                        ? "잠긴 격벽입니다. 본부 단말기에서 해킹해 해금해야 합니다."
                        : "아직 해금되지 않은 격벽입니다. 먼저 해킹하세요.";

                case RequestVerdict.OutOfRange:
                    return "격벽에서 너무 멉니다. 더 가까이 가세요.";

                case RequestVerdict.NotAtTerminal:
                    return "본부 단말기 앞에서만 격벽을 조작할 수 있습니다.";

                case RequestVerdict.Disabled:
                    return IsField(command)
                        ? "이 격벽은 현장에서 열 수 없습니다. 본부에서 열어야 합니다."
                        : "이 격벽은 조작할 수 없습니다.";

                case RequestVerdict.Destroyed:
                    return "부서진 격벽입니다. 더는 여닫을 수 없습니다.";

                default:
                    return null;
            }
        }
    }
}
