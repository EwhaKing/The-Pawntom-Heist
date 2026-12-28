using NUnit.Framework;

namespace Pawntom.Stage.Tests
{
    /// <summary>브루투스가 문을 부술 때의 연출 규칙: 맞을수록 불룩해지고, 조각은 정한 자리에 정확히 멈춘다.</summary>
    public class DoorWreckMotionTests
    {
        [Test]
        [Description("맞을수록 더 밀려 나오고, 부딪힌 자리에서 멀수록 덜 움직인다")]
        public void Bulge_GrowsWithHits_AndFadesWithDistance()
        {
            Assert.AreEqual(0f, DoorWreckMotion.Bulge(0f, 0, 3));
            float first = DoorWreckMotion.Bulge(0f, 1, 3);
            float second = DoorWreckMotion.Bulge(0f, 2, 3);
            Assert.Greater(first, 0.05f, "한 번만 맞아도 눈에 보여야 한다");
            Assert.Greater(second, first * 1.5f);
            Assert.Less(DoorWreckMotion.Bulge(3f, 2, 3), second * 0.05f, "문틀 쪽은 거의 그대로다");
        }

        [Test]
        [Description("떨림은 부딪힌 순간 가장 크고 반 초 안에 잦아든다")]
        public void Shake_DiesOut()
        {
            Assert.AreEqual(1f, DoorWreckMotion.Shake(0f), 0.001f);
            Assert.AreEqual(0f, DoorWreckMotion.Shake(-1f));

            for (float t = 0.6f; t < 2f; t += 0.05f)
            {
                Assert.Less(System.Math.Abs(DoorWreckMotion.Shake(t)), 0.02f);
            }
        }

        [TestCase(2.6f, 1.5f, 0.05f)]
        [TestCase(0.3f, 0.6f, 0.05f)]
        [TestCase(3.7f, 2.4f, 0.2f)]
        [Description("조각은 바닥 아래로 꺼지지 않고 정한 높이에 멈춘다")]
        public void Height_NeverGoesBelowRest(float start, float up, float rest)
        {
            float fall = DoorWreckMotion.FallSeconds(start, up, rest);

            for (float t = 0f; t < fall + 2f; t += 0.01f)
            {
                Assert.GreaterOrEqual(DoorWreckMotion.Height(start, up, rest, t), rest - 0.02f, "시각 " + t);
            }

            Assert.AreEqual(rest, DoorWreckMotion.Height(start, up, rest, fall + 1.5f), 0.001f);
        }

        [Test]
        [Description("정한 자리에 정확히 멈추고 되돌아가지 않는다")]
        public void Travel_ReachesTheChosenSpot()
        {
            float previous = 0f;

            for (float t = 0f; t < 3f; t += 0.01f)
            {
                float now = DoorWreckMotion.Travel(0.7f, t);
                Assert.GreaterOrEqual(now, previous - 0.00001f);
                previous = now;
            }

            Assert.AreEqual(1f, previous, 0.001f);
            Assert.AreEqual(1f, DoorWreckMotion.Turned(0.7f, 1f), 0.0001f);
        }
    }
}
