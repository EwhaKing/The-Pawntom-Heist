using Pawntom.Network;
using UnityEngine;

/// <summary>
/// 격벽 요청이 거부되면(호스트 재검증 또는 로컬 사전 검사) 요청한 플레이어 화면에 이유를 잠깐 띄운다.
/// 문구는 <see cref="WallCommandRule.RejectMessage"/> 가 정한다 — 알릴 필요 없는 거부(연타·중복)는 조용히 넘긴다.
/// <para>
/// <see cref="ControllableWall.LocalRequestRejected"/> 는 요청한 피어에서만 발생하므로 다른 플레이어 화면에는 뜨지 않는다.
/// 씬에 붙일 필요 없이 게임 시작 때 스스로 구독한다.
/// </para>
/// </summary>
public static class WallRequestFeedback
{
    // ControllableWall 이 SubsystemRegistration 에서 이벤트를 비우므로, 그 뒤(BeforeSceneLoad)에 구독한다.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Subscribe()
    {
        ControllableWall.LocalRequestRejected -= HandleRejected;
        ControllableWall.LocalRequestRejected += HandleRejected;
    }

    private static void HandleRejected(ControllableWall wall, WallCommand command, RequestVerdict verdict)
    {
        string message = WallCommandRule.RejectMessage(command, verdict);

        if (message != null)
        {
            InteractPrompt.Flash(message, InteractPrompt.WarningColor);
        }
    }
}
