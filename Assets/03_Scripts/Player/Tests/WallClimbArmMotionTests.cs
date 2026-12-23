using NUnit.Framework;
using Pawntom.Player.Core;
using UnityEngine;

namespace Pawntom.Player.Tests
{
    public class WallClimbArmMotionTests
    {
        private const float Dt = 1f / 60f;
        private const float ClimbSpeed = 0.9f;

        private static WallClimbArmMotion Clinging()
        {
            WallClimbArmMotion motion = new WallClimbArmMotion(new WallClimbArmSettings());

            for (int i = 0; i < 60; i++)
            {
                motion.Tick(Dt, true, 0f);
            }

            return motion;
        }

        [TestCase(ClimbSpeed)]
        [TestCase(-ClimbSpeed)]
        public void Climb_TouchingHand_StaysOnSameSpotOfWall(float speed)
        {
            WallClimbArmMotion motion = Clinging();
            int checkedFrames = 0;

            for (int i = 0; i < 300; i++)
            {
                ClimbHandPose before = motion.GetHand(true);
                motion.Tick(Dt, true, speed);
                ClimbHandPose after = motion.GetHand(true);

                // 같은 접촉 안에서만 비교한다(짚은 손을 옮긴 프레임 제외).
                if (before.Touching && after.Touching && Mathf.Abs(after.Palm.y - before.Palm.y) < 0.1f)
                {
                    Assert.AreEqual(-speed * Dt, after.Palm.y - before.Palm.y, 0.0005f);
                    checkedFrames++;
                }
            }

            Assert.Greater(checkedFrames, 100);
        }

        [Test]
        public void Climb_AlwaysKeepsOneHandOnWall_AndUsesBothHands()
        {
            WallClimbArmMotion motion = Clinging();
            bool rightLifted = false;
            bool leftLifted = false;

            for (int i = 0; i < 300; i++)
            {
                motion.Tick(Dt, true, ClimbSpeed);
                bool right = motion.GetHand(true).Touching;
                bool left = motion.GetHand(false).Touching;
                Assert.IsTrue(right || left);
                rightLifted |= !right;
                leftLifted |= !left;
            }

            Assert.IsTrue(rightLifted && leftLifted);
        }

        [Test]
        public void Stop_PutsLiftedHandBackOnWall_ThenHoldsStill()
        {
            WallClimbArmMotion motion = Clinging();

            while (motion.GetHand(true).Touching && motion.GetHand(false).Touching)
            {
                motion.Tick(Dt, true, ClimbSpeed);
            }

            for (int i = 0; i < 60; i++)
            {
                motion.Tick(Dt, true, 0f);
            }

            Vector3 right = motion.GetHand(true).Palm;
            Assert.IsTrue(motion.GetHand(true).Touching && motion.GetHand(false).Touching);
            motion.Tick(Dt, true, -0.3f); // 매달려 미끄러지는 속도로는 손을 옮기지 않는다
            Assert.AreEqual(right, motion.GetHand(true).Palm);
        }

        [Test]
        public void LettingGo_FadesOutToZero()
        {
            WallClimbArmMotion motion = Clinging();
            Assert.Greater(motion.Weight, 0.95f);

            for (int i = 0; i < 60; i++)
            {
                motion.Tick(Dt, false, 0f);
            }

            Assert.AreEqual(0f, motion.Weight);
        }
    }
}
