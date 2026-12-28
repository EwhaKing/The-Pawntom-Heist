using NUnit.Framework;

namespace Pawntom.Stage.Tests
{
    /// <summary>미닫이 문짝의 위치·폭 계산. 치수는 맵의 폭 6m 문(문짝 3m)에서 가져왔다.</summary>
    public sealed class SlidingDoorMotionTests
    {
        private const float Tolerance = 0.0001f;
        private const float Width = 3f;

        [Test]
        public void Evaluate_Closed_LeafCoversItsHalfAtFullWidth()
        {
            SlidingDoorMotion.Evaluate(Width, 4f, 0f, out float inner, out float scale);

            Assert.AreEqual(0f, inner, Tolerance);
            Assert.AreEqual(1f, scale, Tolerance);
        }

        [Test]
        public void Evaluate_Open_LeafClearsTheDoorway()
        {
            SlidingDoorMotion.Evaluate(Width, 4f, 1f, out float inner, out float scale);

            Assert.AreEqual(Width, inner, Tolerance, "가운데 쪽 끝이 문틀까지 물러나야 통로가 빈다");
            Assert.AreEqual(1f, scale, Tolerance, "벽이 충분하면 줄어들지 않는다");
        }

        [TestCase(2.2f)]
        [TestCase(0.6f)]
        [TestCase(0f)]
        public void Evaluate_ShortWall_LeafNeverPassesTheWallEnd(float pocket)
        {
            for (int i = 0; i <= 20; i++)
            {
                SlidingDoorMotion.Evaluate(Width, pocket, i / 20f, out float inner, out float scale);
                float outer = inner + Width * scale;

                Assert.LessOrEqual(outer, Width + pocket + Width * SlidingDoorMotion.MinScale + Tolerance, "열림 " + i / 20f);
                Assert.Greater(scale, 0f);
            }
        }

        [Test]
        public void Evaluate_ShortWall_InnerEdgeMovesLikeAFullLeaf()
        {
            SlidingDoorMotion.Evaluate(Width, 0.5f, 0.5f, out float shortInner, out _);
            SlidingDoorMotion.Evaluate(Width, 4f, 0.5f, out float longInner, out _);

            Assert.AreEqual(longInner, shortInner, Tolerance, "양쪽 문짝이 같은 속도로 갈라져 보여야 한다");
        }

        [Test]
        public void Advance_ReachesBothEndsAndStops()
        {
            float t = 0f;

            for (int i = 0; i < 100; i++)
            {
                t = SlidingDoorMotion.Advance(t, true, 0.75f, 0.5f, 0.02f);
            }

            Assert.AreEqual(1f, t, Tolerance);

            for (int i = 0; i < 100; i++)
            {
                t = SlidingDoorMotion.Advance(t, false, 0.75f, 0.5f, 0.02f);
            }

            Assert.AreEqual(0f, t, Tolerance);
        }

        [Test]
        public void Advance_IgnoresNegativeTime()
        {
            Assert.AreEqual(0.4f, SlidingDoorMotion.Advance(0.4f, true, 0.75f, 0.5f, -1f), Tolerance);
        }

        [Test]
        public void Ease_KeepsEndsAndIsMonotonic()
        {
            Assert.AreEqual(0f, SlidingDoorMotion.Ease(-1f), Tolerance);
            Assert.AreEqual(1f, SlidingDoorMotion.Ease(2f), Tolerance);

            float last = 0f;

            for (int i = 1; i <= 20; i++)
            {
                float value = SlidingDoorMotion.Ease(i / 20f);
                Assert.Greater(value, last);
                last = value;
            }
        }
    }
}
