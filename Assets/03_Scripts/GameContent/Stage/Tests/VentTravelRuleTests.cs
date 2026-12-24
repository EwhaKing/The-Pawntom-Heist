using System;
using NUnit.Framework;

namespace Pawntom.Stage.Tests
{
    /// <summary>
    /// 천장 덕트 이동 규칙. 치수는 맵의 덕트(바닥 3.9m)와 입구 아래 벽(폭 1.2m), player.prefab(몸 반지름 0.4m, 키 1.55m)에서 가져왔다.
    /// </summary>
    public sealed class VentTravelRuleTests
    {
        private const float DuctY = 3.9f;
        private const float Tolerance = 0.001f;

        // 오르는 벽은 +Z 쪽에 있다. 서는 점은 벽면에서 몸 반지름만큼 떨어진 원점이고, 입구 안쪽 점은 벽 쪽으로 1m.
        private static readonly StageVector Floor = new StageVector(0f, 0f, 0f);
        private static readonly StageVector Duct = new StageVector(0f, DuctY, 1f);
        private static readonly StageVector Into = new StageVector(0f, 0f, 1f);

        private static VentUseRequest ValidRequest(VentUse target)
        {
            return new VentUseRequest
            {
                Pressed = true,
                Target = target,
                CatAllowed = true,
                Parkouring = target == VentUse.Enter,
                Phase = target == VentUse.Exit ? VentPhase.InDuct : VentPhase.None,
            };
        }

        /// <summary>벽(+Z)에서 오른쪽으로 yaw 도, 위로 elevation 도 돌린 시선.</summary>
        private static StageVector Look(float yaw, float elevation = 0f)
        {
            double y = yaw * Math.PI / 180.0;
            double e = elevation * Math.PI / 180.0;
            return new StageVector((float)(Math.Sin(y) * Math.Cos(e)), (float)Math.Sin(e), (float)(Math.Cos(y) * Math.Cos(e)));
        }

        private static bool CanMountFrom(float side, float back, float yaw = 0f, bool loose = false, float feetY = 0f)
        {
            return VentTravelRule.TryScoreMount(new StageVector(side, feetY, -back), Look(yaw), Floor, Into, loose, out _);
        }

        private static bool IsAtMouth(float side, float y)
        {
            return VentTravelRule.IsAtMouth(new StageVector(side, y, 0f), Floor, Duct, Into);
        }

        // ───────── 판정 ─────────

        [TestCase(true, false, true)]
        [TestCase(true, true, false)]
        [TestCase(false, true, false)]
        [TestCase(false, false, false)]
        public void IsPressEdge_OnlyFirstDownTick(bool isDown, bool wasDown, bool expected)
        {
            Assert.AreEqual(expected, VentTravelRule.IsPressEdge(isDown, wasDown));
        }

        [TestCase(VentUse.Mount, VentDecision.Mount)]
        [TestCase(VentUse.Enter, VentDecision.Enter)]
        [TestCase(VentUse.Exit, VentDecision.Exit)]
        [TestCase(VentUse.None, VentDecision.None)]
        public void Decide_ValidPress_FollowsTarget(VentUse target, VentDecision expected)
        {
            Assert.AreEqual(expected, VentTravelRule.Decide(ValidRequest(target)));
        }

        [Test]
        public void Decide_NotPressed_None()
        {
            VentUseRequest request = ValidRequest(VentUse.Mount);
            request.Pressed = false;

            Assert.AreEqual(VentDecision.None, VentTravelRule.Decide(request));
        }

        [TestCase(VentUse.Mount)]
        [TestCase(VentUse.Enter)]
        public void Decide_GoingUpWithOtherCat_Denied(VentUse target)
        {
            VentUseRequest request = ValidRequest(target);
            request.CatAllowed = false;

            Assert.AreEqual(VentDecision.DeniedCat, VentTravelRule.Decide(request));
        }

        [Test]
        public void Decide_ExitWithOtherCat_AllowedSoNobodyIsTrapped()
        {
            VentUseRequest request = ValidRequest(VentUse.Exit);
            request.CatAllowed = false;

            Assert.AreEqual(VentDecision.Exit, VentTravelRule.Decide(request));
        }

        [TestCase(VentPhase.Climbing)]
        [TestCase(VentPhase.Dropping)]
        [TestCase(VentPhase.Mounting)]
        public void Decide_WhileRiding_Busy(VentPhase phase)
        {
            VentUseRequest request = ValidRequest(VentUse.Exit);
            request.Phase = phase;

            Assert.AreEqual(VentDecision.Busy, VentTravelRule.Decide(request));
        }

        [Test]
        public void Decide_Dead_Busy()
        {
            VentUseRequest request = ValidRequest(VentUse.Enter);
            request.Dead = true;

            Assert.AreEqual(VentDecision.Busy, VentTravelRule.Decide(request));
        }

        [TestCase(VentUse.Mount)]
        [TestCase(VentUse.Exit)]
        public void Decide_ParkouringWithInteract_Busy(VentUse target)
        {
            VentUseRequest request = ValidRequest(target);
            request.Parkouring = true;

            Assert.AreEqual(VentDecision.Busy, VentTravelRule.Decide(request));
        }

        [Test]
        public void Decide_EnterWithoutClimbing_Busy()
        {
            // 덕트에는 벽을 타고 올라온 몸만 들어간다. 바닥에서 바로 끌려 올라가지 않는다.
            VentUseRequest request = ValidRequest(VentUse.Enter);
            request.Parkouring = false;

            Assert.AreEqual(VentDecision.Busy, VentTravelRule.Decide(request));
        }

        [Test]
        public void Decide_PressAlreadyUsedByPickup_Busy()
        {
            VentUseRequest request = ValidRequest(VentUse.Mount);
            request.Locked = true;

            Assert.AreEqual(VentDecision.Busy, VentTravelRule.Decide(request));
        }

        [TestCase(VentPhase.Climbing, VentPhase.InDuct)]
        [TestCase(VentPhase.Dropping, VentPhase.None)]
        [TestCase(VentPhase.Mounting, VentPhase.None)]
        public void PhaseAfterArrival_ByDirection(VentPhase phase, VentPhase expected)
        {
            Assert.AreEqual(expected, VentTravelRule.PhaseAfterArrival(phase));
        }

        [TestCase(4.03f, false)]
        [TestCase(4.4f, false)]
        [TestCase(0.1f, true)]
        [TestCase(2.6f, true)]
        public void HasLeftDuct_ByHeight(float feetY, bool expected)
        {
            Assert.AreEqual(expected, VentTravelRule.HasLeftDuct(feetY, DuctY));
        }

        // ───────── 대상 선택 ─────────

        [TestCase(0f, 0f)]
        [TestCase(0f, 0.85f)]
        [TestCase(0.7f, 0.4f)]
        [TestCase(-0.7f, 0.4f)]
        public void TryScoreMount_InFrontOfShaft_Hits(float side, float back)
        {
            Assert.IsTrue(CanMountFrom(side, back));
        }

        [TestCase(0f, 1.2f)]
        [TestCase(1.2f, 0f)]
        [TestCase(-1.2f, 0f)]
        public void TryScoreMount_OutOfArmsReach_Misses(float side, float back)
        {
            Assert.IsFalse(CanMountFrom(side, back, 0f, true));
        }

        [TestCase(50f, true)]
        [TestCase(-50f, true)]
        [TestCase(75f, false)]
        [TestCase(180f, false)]
        public void TryScoreMount_ByFacingAngle(float yaw, bool expected)
        {
            Assert.AreEqual(expected, CanMountFrom(0f, 0.5f, yaw));
        }

        [TestCase(60f)]
        [TestCase(-60f)]
        public void TryScoreMount_LookingUpOrDown_StillHits(float elevation)
        {
            var feet = new StageVector(0f, 0f, -0.5f);

            Assert.IsTrue(VentTravelRule.TryScoreMount(feet, Look(0f, elevation), Floor, Into, false, out _));
        }

        [Test]
        public void TryScoreMount_OtherFloorHeight_Misses()
        {
            Assert.IsFalse(CanMountFrom(0f, 0.5f, 0f, false, 1.5f));
        }

        [TestCase(0f, 1f, 0f)]
        [TestCase(0.9f, 0f, 0f)]
        [TestCase(0f, 0.5f, 57f)]
        public void TryScoreMount_JustOutsideStrictRange_LooseStillHits(float side, float back, float yaw)
        {
            Assert.IsFalse(CanMountFrom(side, back, yaw));
            Assert.IsTrue(CanMountFrom(side, back, yaw, true));
        }

        [TestCase(0f, 0.45f, false)]
        [TestCase(0f, 2.7f, false)]
        [TestCase(0f, 2.85f, true)]
        [TestCase(0.5f, 3f, true)]
        [TestCase(0.7f, 3f, false)]
        public void IsAtMouth_OnlyAtTopOfShaft(float side, float y, bool expected)
        {
            Assert.AreEqual(expected, IsAtMouth(side, y));
        }

        [Test]
        public void HangPoint_IsBelowMouthOnShaftAxis()
        {
            // 나온 자리에서 곧바로 입구에 다시 닿으면 W 를 누르고 있던 플레이어가 덕트로 되돌아간다.
            StageVector hang = VentTravelRule.HangPoint(Floor, Duct);
            const float pivotLift = 0.13f;

            Assert.AreEqual(Floor.X, hang.X, Tolerance);
            Assert.AreEqual(Floor.Z, hang.Z, Tolerance);
            Assert.IsFalse(IsAtMouth(0f, hang.Y + pivotLift));
            Assert.Greater(hang.Y, 2f);
        }

        [TestCase(0.1f, 0.1f)]
        [TestCase(0.7f, 0.2f)]
        [TestCase(-0.7f, -0.2f)]
        public void MountPoint_KeepsSideWithinShaft(float side, float expected)
        {
            StageVector point = VentTravelRule.MountPoint(new StageVector(side, 0f, -0.6f), Floor, Into);

            Assert.IsTrue(StageVector.SqrDistance(point, new StageVector(expected, VentTravelRule.MountLift, 0f)) <
                          Tolerance * Tolerance);
        }

        [Test]
        public void MountPoint_OtherWallDirection_KeepsSide()
        {
            var into = new StageVector(-1f, 0f, 0f);
            StageVector point = VentTravelRule.MountPoint(new StageVector(0.5f, 0f, 0.15f), Floor, into);

            Assert.IsTrue(StageVector.SqrDistance(point, new StageVector(0f, VentTravelRule.MountLift, 0.15f)) <
                          Tolerance * Tolerance);
        }

        [TestCase(0f, true)]
        [TestCase(0.9f, true)]
        [TestCase(1.05f, false)]
        public void TryScoreExit_ByHorizontalDistance(float distance, bool expected)
        {
            var feet = new StageVector(distance, DuctY + 0.13f, 0f);

            Assert.AreEqual(expected, VentTravelRule.TryScoreExit(feet, new StageVector(0f, DuctY, 0f), false, out _));
        }

        [TestCase(1f)]
        [TestCase(-1f)]
        public void ExitScore_SameSpotInThinWall_PrefersMouthPlayerLooksAt(float lookZ)
        {
            // 두 입구의 덕트 안쪽 방향은 서로 반대다. 입구 A 는 +Z 가 안쪽이라 -Z 를 보면 A 로 나간다.
            StageVector look = new StageVector(0f, -0.4f, lookZ);
            float mouthA = VentTravelRule.ExitScore(0.1f, look, new StageVector(0f, 0f, 1f));
            float mouthB = VentTravelRule.ExitScore(0.1f, look, new StageVector(0f, 0f, -1f));
            Assert.AreEqual(lookZ < 0f, mouthA < mouthB);
        }

        [Test]
        public void ExitScore_LookingStraightDown_KeepsDistance()
        {
            Assert.AreEqual(0.4f, VentTravelRule.ExitScore(0.4f, new StageVector(0f, -1f, 0f), new StageVector(0f, 0f, 1f)), 0.0001f);
        }

        [Test]
        public void TryScoreExit_FromFloorBelow_Misses()
        {
            Assert.IsFalse(VentTravelRule.TryScoreExit(Floor, Duct, false, out _));
        }

        [Test]
        public void TryScoreExit_OutsideDuctSideWall_MissesEvenWhenLoose()
        {
            // 덕트와 같은 높이의 바깥에 있어도 몸(반지름 0.4m)이 벽에서 떨어져 있으면 내려가기가 잡히지 않는다.
            var feet = new StageVector(1.2f, DuctY, Duct.Z);

            Assert.IsFalse(VentTravelRule.TryScoreExit(feet, Duct, true, out _));
        }

        // ───────── 이동 경로 ─────────

        [TestCase(0f, 0f)]
        [TestCase(0.3f, 0.5f)]
        [TestCase(0.6f, 1f)]
        [TestCase(5f, 1f)]
        public void Progress_ClampsToDuration(float elapsed, float expected)
        {
            Assert.AreEqual(expected, VentTravelRule.Progress(elapsed, 0.6f), Tolerance);
        }

        [Test]
        public void Progress_ZeroDuration_FinishesImmediately()
        {
            Assert.AreEqual(1f, VentTravelRule.Progress(0f, 0f), Tolerance);
        }

        [Test]
        public void Evaluate_IntoDuct_RisesInFrontOfShaftThenMovesIn()
        {
            var from = new StageVector(0f, 2.8f, 0f);

            for (int i = 0; i <= 100; i++)
            {
                StageVector point = VentTravelRule.Evaluate(from, from, Duct, i / 100f);

                // 덕트 바닥보다 0.3m 넘게 낮은 동안에는 몸(반지름 0.4m)이 벽면을 파고들지 않는다.
                if (point.Y < DuctY - 0.3f)
                {
                    Assert.Less(point.Z, 0.05f, "진행 " + i);
                }
            }

            Assert.IsTrue(StageVector.SqrDistance(VentTravelRule.Evaluate(from, from, Duct, 1f), Duct) < Tolerance);
        }

        [Test]
        public void Evaluate_OutOfDuct_LeavesMouthBeforeGoingDown()
        {
            StageVector hang = VentTravelRule.HangPoint(Floor, Duct);

            for (int i = 0; i <= 100; i++)
            {
                StageVector point = VentTravelRule.Evaluate(Duct, hang, hang, i / 100f);

                if (point.Y < DuctY - 0.3f)
                {
                    Assert.Less(point.Z, 0.05f, "진행 " + i);
                }
            }

            Assert.IsTrue(StageVector.SqrDistance(VentTravelRule.Evaluate(Duct, hang, hang, 1f), hang) < Tolerance);
        }

        [Test]
        public void EvaluateMount_EndsExactlyAtFromAndTo()
        {
            var from = new StageVector(0.4f, 0f, -0.7f);
            StageVector to = VentTravelRule.MountPoint(from, Floor, Into);

            Assert.IsTrue(StageVector.SqrDistance(VentTravelRule.EvaluateMount(from, to, 0f), from) < Tolerance * Tolerance);
            Assert.IsTrue(StageVector.SqrDistance(VentTravelRule.EvaluateMount(from, to, 1f), to) < Tolerance * Tolerance);
        }

        // ───────── 덕트 안 보호 ─────────

        [TestCase(VentPhase.None, false)]
        [TestCase(VentPhase.Climbing, true)]
        [TestCase(VentPhase.InDuct, true)]
        [TestCase(VentPhase.Dropping, true)]
        [TestCase(VentPhase.Mounting, false)]
        public void IsInsideVent_FromMouthToMouth(VentPhase phase, bool expected)
        {
            Assert.AreEqual(expected, VentTravelRule.IsInsideVent(phase));
        }

        [Test]
        public void IsInsideVent_AfterDropping_EndsProtection()
        {
            Assert.IsFalse(VentTravelRule.IsInsideVent(VentTravelRule.PhaseAfterArrival(VentPhase.Dropping)));
        }

        // ───────── 기는 자세 ─────────

        [TestCase(VentPhase.None, false)]
        [TestCase(VentPhase.Climbing, true)]
        [TestCase(VentPhase.InDuct, true)]
        [TestCase(VentPhase.Dropping, false)]
        [TestCase(VentPhase.Mounting, false)]
        public void IsCrawling_FromMouthUntilLeavingDuct(VentPhase phase, bool expected)
        {
            Assert.AreEqual(expected, VentTravelRule.IsCrawling(phase));
        }

        // ───────── 도착 자리 ─────────

        [Test]
        public void LandingOffset_First_IsOriginalSpot()
        {
            Assert.AreEqual(new StageVector(0f, 0f, 0f), VentTravelRule.LandingOffset(0));
        }

        [Test]
        public void LandingOffset_AllOthers_ClearAnotherPlayerAtCenter()
        {
            // 몸 반지름 0.4m 둘이 겹치지 않으려면 0.8m 보다 멀어야 한다.
            for (int i = 1; i < VentTravelRule.LandingCandidateCount; i++)
            {
                Assert.Greater(StageVector.SqrDistance(default, VentTravelRule.LandingOffset(i)), 0.8f * 0.8f, "후보 " + i);
            }
        }

        [TestCase(1f, 0)]
        [TestCase(9f, 1)]
        public void NearestMouth_InsideDuct_PicksCloserMouth(float z, int expected)
        {
            StageVector[] mouths = { new StageVector(0f, DuctY, 0f), new StageVector(0f, DuctY, 10f) };

            Assert.AreEqual(expected, VentTravelRule.NearestMouth(new StageVector(0f, DuctY, z), mouths));
        }

        [Test]
        public void NearestMouth_NoMouths_ReturnsMinusOne()
        {
            Assert.AreEqual(-1, VentTravelRule.NearestMouth(default, Array.Empty<StageVector>()));
        }

        [TestCase(1, 1f)]
        [TestCase(2, -1f)]
        public void LandingOffset_NearestAlternatives_RunAlongDuct(int index, float expectedZ)
        {
            Assert.AreEqual(expectedZ, VentTravelRule.LandingOffset(index).Z, Tolerance);
        }
    }
}
