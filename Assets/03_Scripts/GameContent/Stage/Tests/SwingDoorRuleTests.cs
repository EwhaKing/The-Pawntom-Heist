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

        [Test]
        [Description("닫힌 문 바로 앞에 서 있으면 문이 닿지 않는 곳까지 물러난다")]
        public void InFrontOfClosedDoor_StepsOutOfReach()
        {
            var body = new StageVector(-0.75f, 0f, 0.5f);

            Assert.IsTrue(SwingDoorRule.TryStepBack(Door(0f), body, Body, out StageVector way, out float distance));

            var after = new StageVector(body.X + way.X * distance, 0f, body.Z + way.Z * distance);
            Assert.GreaterOrEqual(System.Math.Sqrt(after.X * after.X + after.Z * after.Z), 1.5 + Body);
            Assert.Greater(after.Z, body.Z, "금고 쪽이 아니라 뒤로 물러나야 한다");
            Assert.IsFalse(SwingDoorRule.TryStepBack(Door(0f), after, Body, out _, out _), "물러난 뒤에는 더 밀지 않는다");
        }

        [Test]
        [Description("문 길이보다 멀리 서 있으면 밀지 않는다")]
        public void OutOfReach_IsLeftAlone()
        {
            Assert.IsFalse(SwingDoorRule.TryStepBack(Door(0f), new StageVector(-0.75f, 0f, 2.2f), Body, out _, out _));
        }

        [Test]
        [Description("문이 이미 지나간 자리는 밀지 않는다")]
        public void BehindTheMovingDoor_IsLeftAlone()
        {
            var body = new StageVector(-0.9f, 0f, 0.4f);

            Assert.IsTrue(SwingDoorRule.TryStepBack(Door(10f), body, Body, out _, out _));
            Assert.IsFalse(SwingDoorRule.TryStepBack(Door(80f), body, Body, out _, out _));
        }

        [Test]
        [Description("다 열린 문이 닿지 않는 금고 옆은 밀지 않는다")]
        public void BesideTheVault_IsLeftAlone()
        {
            Assert.IsFalse(SwingDoorRule.TryStepBack(Door(0f), new StageVector(0.9f, 0f, -0.3f), Body, out _, out _));
        }

        [Test]
        [Description("경첩에 딱 붙어 있어도 문이 열리는 쪽으로 물러난다")]
        public void AtTheHinge_StepsToTheFront()
        {
            Assert.IsTrue(SwingDoorRule.TryStepBack(Door(0f), new StageVector(0f, 0f, 0f), Body, out StageVector way, out _));
            Assert.AreEqual(1f, way.Z, 0.001f);
        }
    }
}
