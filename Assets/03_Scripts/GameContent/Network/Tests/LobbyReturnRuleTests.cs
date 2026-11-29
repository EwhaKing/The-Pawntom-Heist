#if UNITY_INCLUDE_TESTS
using NUnit.Framework;

namespace Pawntom.Network.Tests
{
    /// <summary>
    /// 결과 뒤 로비 복귀 — 호스트는 클라이언트에게 정상 종료를 알린 뒤 나가고, 클라이언트는 자기만 나간다.
    /// 결과 전·중복 요청은 무시한다(NETWORK_RECOVERY 단일 정리 경로, LeaveSessionAsync).
    /// </summary>
    public class LobbyReturnRuleTests
    {
        [TestCase(true)]
        [TestCase(false)]
        public void OnRequest_BeforeResult_Ignores(bool isHost)
        {
            Assert.AreEqual(LobbyReturnAction.Ignore, LobbyReturnRule.OnRequest(false, false, isHost));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void OnRequest_AlreadyLeaving_Ignores(bool isHost)
        {
            Assert.AreEqual(LobbyReturnAction.Ignore, LobbyReturnRule.OnRequest(true, true, isHost));
        }

        [Test]
        public void OnRequest_HostAfterResult_NotifiesClientsThenLeaves()
        {
            Assert.AreEqual(LobbyReturnAction.NotifyClientsThenLeave, LobbyReturnRule.OnRequest(true, false, true));
        }

        [Test]
        public void OnRequest_ClientAfterResult_LeavesSelf()
        {
            Assert.AreEqual(LobbyReturnAction.LeaveSelf, LobbyReturnRule.OnRequest(true, false, false));
        }

        [Test]
        public void OnHostNotice_Client_Leaves()
        {
            Assert.IsTrue(LobbyReturnRule.ShouldLeaveOnHostNotice(false, false));
        }

        [Test]
        public void OnHostNotice_ClientAlreadyLeaving_Ignores()
        {
            Assert.IsFalse(LobbyReturnRule.ShouldLeaveOnHostNotice(true, false));
        }

        [Test]
        public void OnHostNotice_Host_Ignores()
        {
            // RpcTargets.All 은 호스트에서도 실행된다 — 호스트는 지연 뒤 스스로 나간다.
            Assert.IsFalse(LobbyReturnRule.ShouldLeaveOnHostNotice(false, true));
        }

        [TestCase(-1f, LobbyReturnRule.MinHostLeaveDelaySeconds)]
        [TestCase(0.75f, 0.75f)]
        [TestCase(10f, LobbyReturnRule.MaxHostLeaveDelaySeconds)]
        public void ClampHostLeaveDelay_KeepsDelayInRange(float input, float expected)
        {
            Assert.AreEqual(expected, LobbyReturnRule.ClampHostLeaveDelay(input), 1e-5f);
        }
    }
}
#endif
