using System;
using NUnit.Framework;

namespace Pawntom.Stage.Tests
{
    /// <summary>
    /// 천장 덕트 이동 규칙. 치수는 승인된 기믹 사양(덕트 바닥 약 3.0m, 안쪽 폭 1.6m)과
    /// player.prefab(눈높이 약 0.8m, 위로 60도까지 올려다봄)에서 가져왔다.
    /// </summary>
    public sealed class VentTravelRuleTests
    {
        private const float DuctY = 3f;
        private const float EyeHeight = 0.8f;
        private const float Tolerance = 0.001f;

        private static readonly StageVector Floor = new StageVector(0f, 0f, 0f);
        private static readonly StageVector Grille = new StageVector(0f, DuctY, 0f);

        private static VentUseRequest ValidRequest(VentUse target)
        {
            return new VentUseRequest
            {
                Pressed = true,
                Target = target,
                CatAllowed = true,
                Phase = target == VentUse.Exit ? VentPhase.InDuct : VentPhase.None,
            };
        }

        /// <summary>+Z 쪽을 elevation 도만큼 올려다보는 시선.</summary>
        private static StageVector LookUp(float elevation)
        {
            double radians = elevation * Math.PI / 180.0;
            return new StageVector(0f, (float)Math.Sin(radians), (float)Math.Cos(radians));
        }

        /// <summary>그릴에서 -Z 로 distance 만큼 떨어져 서서 그릴 쪽(+Z)을 올려다본다.</summary>
        private static bool CanEnterFrom(float distance, float elevation, bool loose = false, float feetY = 0f)
        {
            var feet = new StageVector(0f, feetY, -distance);
            var eye = new StageVector(0f, feetY + EyeHeight, -distance);
            return VentTravelRule.TryScoreEnter(feet, eye, LookUp(elevation), Floor, Grille, loose, out _);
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
            VentUseRequest request = ValidRequest(VentUse.Enter);
            request.Pressed = false;

            Assert.AreEqual(VentDecision.None, VentTravelRule.Decide(request));
        }

        [Test]
        public void Decide_EnterWithOtherCat_Denied()
        {
            VentUseRequest request = ValidRequest(VentUse.Enter);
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

        [Test]
        public void Decide_Parkouring_Busy()
        {
            VentUseRequest request = ValidRequest(VentUse.Enter);
            request.Parkouring = true;

            Assert.AreEqual(VentDecision.Busy, VentTravelRule.Decide(request));
        }

        [Test]
        public void Decide_PressAlreadyUsedByPickup_Busy()
        {
            VentUseRequest request = ValidRequest(VentUse.Enter);
            request.Locked = true;

            Assert.AreEqual(VentDecision.Busy, VentTravelRule.Decide(request));
        }

        [TestCase(VentPhase.Climbing, VentPhase.InDuct)]
        [TestCase(VentPhase.Dropping, VentPhase.None)]
        public void PhaseAfterArrival_ByDirection(VentPhase phase, VentPhase expected)
        {
            Assert.AreEqual(expected, VentTravelRule.PhaseAfterArrival(phase));
        }

        [TestCase(3.1f, false)]
        [TestCase(3.5f, false)]
        [TestCase(0.1f, true)]
        [TestCase(6f, true)]
        public void HasLeftDuct_ByHeight(float feetY, bool expected)
        {
            Assert.AreEqual(expected, VentTravelRule.HasLeftDuct(feetY, DuctY));
        }

        // ───────── 대상 선택 ─────────

        [TestCase(0f)]
        [TestCase(1.2f)]
        [TestCase(1.7f)]
        public void TryScoreEnter_LookingUpAtMaxPitchWithinRange_Hits(float distance)
        {
            // 위로 60도가 시점 한계다. 바로 아래(0m)에서도 겨눌 수 있어야 한다.
            Assert.IsTrue(CanEnterFrom(distance, 60f));
        }

        [Test]
        public void TryScoreEnter_BeyondRadius_Misses()
        {
            Assert.IsFalse(CanEnterFrom(1.9f, 50f));
        }

        [TestCase(0f)]
        [TestCase(20f)]
        [TestCase(29f)]
        public void TryScoreEnter_NotLookingUpEnough_Misses(float elevation)
        {
            Assert.IsFalse(CanEnterFrom(1.7f, elevation));
        }

        [Test]
        public void TryScoreEnter_LookingAwayFromGrille_Misses()
        {
            var feet = new StageVector(0f, 0f, 1.5f);
            var eye = new StageVector(0f, EyeHeight, 1.5f);

            Assert.IsFalse(VentTravelRule.TryScoreEnter(feet, eye, LookUp(45f), Floor, Grille, false, out _));
        }

        [Test]
        public void TryScoreEnter_OtherFloorHeight_Misses()
        {
            Assert.IsFalse(CanEnterFrom(0.5f, 60f, false, 1.5f));
        }

        [TestCase(1.9f, 50f)]
        [TestCase(1.7f, 27f)]
        public void TryScoreEnter_JustOutsideStrictRange_LooseStillHits(float distance, float elevation)
        {
            Assert.IsTrue(CanEnterFrom(distance, elevation, true));
        }

        [TestCase(0f, true)]
        [TestCase(0.9f, true)]
        [TestCase(1.05f, false)]
        public void TryScoreExit_ByHorizontalDistance(float distance, bool expected)
        {
            var feet = new StageVector(distance, DuctY + 0.13f, 0f);

            Assert.AreEqual(expected, VentTravelRule.TryScoreExit(feet, Grille, false, out _));
        }

        [Test]
        public void TryScoreExit_FromFloorBelow_Misses()
        {
            Assert.IsFalse(VentTravelRule.TryScoreExit(Floor, Grille, false, out _));
        }

        [Test]
        public void TryScoreExit_OutsideDuctSideWall_MissesEvenWhenLoose()
        {
            // 덕트와 같은 높이의 바깥에 있어도 몸(반지름 0.4m)이 벽에서 떨어져 있으면 내려가기가 잡히지 않는다.
            var feet = new StageVector(1.2f, DuctY, 0f);

            Assert.IsFalse(VentTravelRule.TryScoreExit(feet, Grille, true, out _));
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

        [TestCase(0f, 1.5f, 0f, 0.5f)]
        [TestCase(1f, 0f, 3f, 1f)]
        public void Evaluate_EndsExactlyAtFromAndTo(float t, float x, float y, float z)
        {
            StageVector point = VentTravelRule.Evaluate(
                new StageVector(1.5f, 0f, 0.5f), Grille, new StageVector(0f, 3f, 1f), t);

            Assert.IsTrue(StageVector.SqrDistance(point, new StageVector(x, y, z)) < Tolerance * Tolerance);
        }

        [TestCase(0f, 3f)]
        [TestCase(3f, 0f)]
        public void Evaluate_MiddleOfRide_IsOnGrilleAxis(float fromY, float toY)
        {
            StageVector point = VentTravelRule.Evaluate(
                new StageVector(1.5f, fromY, 0.5f), Grille, new StageVector(0f, toY, 1f), 0.5f);

            Assert.IsTrue(StageVector.SqrDistance(point, new StageVector(0f, 1.5f, 0f)) < Tolerance);
        }

        // ───────── 덕트 안 보호 ─────────

        [TestCase(VentPhase.None, false)]
        [TestCase(VentPhase.Climbing, true)]
        [TestCase(VentPhase.InDuct, true)]
        [TestCase(VentPhase.Dropping, true)]
        public void IsInsideVent_FromGrabToLanding(VentPhase phase, bool expected)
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
        public void IsCrawling_FromGrabUntilLeavingDuct(VentPhase phase, bool expected)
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

        [TestCase(1, 1f)]
        [TestCase(2, -1f)]
        public void LandingOffset_NearestAlternatives_RunAlongDuct(int index, float expectedZ)
        {
            Assert.AreEqual(expectedZ, VentTravelRule.LandingOffset(index).Z, Tolerance);
        }
    }
}
