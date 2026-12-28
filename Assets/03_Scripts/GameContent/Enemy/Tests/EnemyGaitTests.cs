using NUnit.Framework;
using Pawntom.Enemy.Core;

namespace Pawntom.Enemy.Tests
{
    /// <summary>적의 걸음걸이 경계와 재생 배율. 클립 속도는 프리팹에 적힌 실측값이다.</summary>
    public sealed class EnemyGaitTests
    {
        private const float DogWalk = 1.31f;
        private const float DogRun = 1.75f;
        private const float BrutusWalk = 2.0632498f;
        private const float BrutusRun = 2.75625f;

        [Test]
        [Description("K-9(순찰 2, 추격 3.8)의 경계는 순찰·추격 속도 그대로다")]
        public void Dog_KeepsPatrolAndChaseAsBoundaries()
        {
            float walk = EnemyGait.TopWalkSpeed(2f, DogWalk);
            Assert.AreEqual(2f, walk, 0.0001f);
            Assert.AreEqual(3.8f, EnemyGait.FullRunSpeed(3.8f, walk, DogRun), 0.0001f);
        }

        [Test]
        [Description("브루투스는 순찰 속도(10)에서 이미 뛰는 동작이고, 발이 몸을 따라간다")]
        public void Brutus_RunsWhilePatrolling_WithoutSliding()
        {
            float walk = EnemyGait.TopWalkSpeed(10f, BrutusWalk);
            float run = EnemyGait.FullRunSpeed(20f, walk, BrutusRun);
            Assert.Less(walk, 10f);
            Assert.Less(run, 10f, "순찰 속도면 온전히 뛰는 동작이어야 한다");
            Assert.Greater(run, walk);

            float playback = EnemyGait.Playback(10f, 2f, BrutusWalk, BrutusRun);
            Assert.Less(playback, EnemyGait.MaxPlayback, "한계에 걸리면 발이 미끄러진다");
            Assert.AreEqual(10f, playback * BrutusRun, 0.001f, "다리가 나아가는 속도 = 몸이 나아가는 속도");
        }

        [Test]
        [Description("재생 배율은 위아래 한계를 넘지 않는다")]
        public void Playback_IsClamped()
        {
            Assert.AreEqual(EnemyGait.MinPlayback, EnemyGait.Playback(0f, 0f, DogWalk, DogRun));
            Assert.AreEqual(EnemyGait.MaxPlayback, EnemyGait.Playback(100f, 2f, DogWalk, DogRun));
            Assert.AreEqual(1f, EnemyGait.Playback(DogWalk, 1f, DogWalk, DogRun), 0.0001f);
            Assert.AreEqual(1f, EnemyGait.Playback(DogRun, 2f, DogWalk, DogRun), 0.0001f);
        }

        [Test]
        [Description("추격이 순찰보다 느리게 설정돼도 뛰기 경계는 걷기 경계보다 위다")]
        public void FullRunSpeed_StaysAboveWalk()
        {
            Assert.Greater(EnemyGait.FullRunSpeed(1f, 2f, DogRun), 2f);
        }
    }
}
