using NUnit.Framework;

namespace Pawntom.Stage.Tests
{
    /// <summary>금고 문이 열릴 때 앞에 선 고양이가 문에 뚫리지 않고 뒤로 물러난다.</summary>
    public sealed class SwingDoorRuleTests
    {
        private const float Body = 0.35f;

        // 경첩은 원점, 닫힌 문은 -X 로 1.5m, 열리는 쪽은 +Z (게임 금고와 같은 모양).
        private static SwingDoor Door(float angle)
        {
            return new SwingDoor(
                new StageVector(0f, 0f, 0f), new StageVector(-1f, 0f, 0f), new StageVector(0f, 0f, 1f), 1.5f, angle, 112f);
        }

        private static bool StepsBack(float doorAngle, float x, float z, out float distance)
        {
            return SwingDoorRule.TryStepBack(Door(doorAngle), new StageVector(x, 0f, z), Body, out distance);
        }

        [TestCase(-0.75f, 0.5f)]
        [TestCase(-1.4f, 0.4f)]
        [TestCase(-0.1f, 0.6f)]
        [Description("닫힌 문 앞 어디에 서 있든 곧장 뒤로 물러나 문이 닿지 않는 곳에서 멈춘다")]
        public void InFrontOfClosedDoor_StepsStraightBackOutOfReach(float x, float z)
        {
            Assert.IsTrue(StepsBack(0f, x, z, out float distance));

            float after = z + distance;
            Assert.GreaterOrEqual(System.Math.Sqrt(x * x + after * after), 1.5 + Body);
            Assert.IsFalse(StepsBack(0f, x, after, out _), "물러난 뒤에는 더 밀지 않는다");
        }

        [Test]
        [Description("문 길이보다 멀리 서 있으면 밀지 않는다")]
        public void OutOfReach_IsLeftAlone()
        {
            Assert.IsFalse(StepsBack(0f, -0.75f, 2.2f, out _));
        }

        [Test]
        [Description("문이 이미 지나간 자리는 밀지 않는다")]
        public void BehindTheMovingDoor_IsLeftAlone()
        {
            Assert.IsTrue(StepsBack(10f, -0.9f, 0.4f, out _));
            Assert.IsFalse(StepsBack(80f, -0.9f, 0.4f, out _));
        }

        [Test]
        [Description("다 열린 문이 닿지 않는 금고 옆은 밀지 않는다")]
        public void BesideTheVault_IsLeftAlone()
        {
            Assert.IsFalse(StepsBack(0f, 0.9f, -0.3f, out _));
        }

        [Test]
        [Description("경첩에 딱 붙어 있어도 물러난다")]
        public void AtTheHinge_StepsBack()
        {
            Assert.IsTrue(StepsBack(0f, 0f, 0f, out float distance));
            Assert.Greater(distance, 1.5f + Body);
        }
    }
}
