#if UNITY_INCLUDE_TESTS
using NUnit.Framework;

namespace Pawntom.Network.Tests
{
    /// <summary>실패 판정·생존 보너스 입력(스폰된 인원 / 생존 인원) 조립.</summary>
    public class StageHeadcountTests
    {
        [Test]
        public void Empty_HasNoPlayers()
        {
            Assert.AreEqual(0, new StageHeadcount().Spawned);
        }

        [Test]
        public void Add_CountsEveryPlayerAsSpawned()
        {
            var count = new StageHeadcount();
            count.Add(false);
            count.Add(true);
            count.Add(true);

            Assert.AreEqual(3, count.Spawned);
        }

        [Test]
        public void Add_CountsOnlyLivingAsAlive()
        {
            var count = new StageHeadcount();
            count.Add(false);
            count.Add(true);
            count.Add(true);

            Assert.AreEqual(1, count.Alive);
        }
    }
}
#endif
