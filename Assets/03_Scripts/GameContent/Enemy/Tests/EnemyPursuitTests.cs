using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using Pawntom.Enemy.Core;
using UnityEngine;
using UnityEngine.TestTools.Constraints;
using ConstraintIs = UnityEngine.TestTools.Constraints.Is;

namespace Pawntom.Enemy.Tests
{
    /// <summary>
    /// 추격·수색·순찰을 자연스럽게 만드는 규칙: 유예 뒤 추정 이동, 수색 순서, 막힘 포기, 두리번거림, 감속, 닿을 수 없는 대상.
    /// <para>스텁은 <c>EnemyBrainTests.cs</c> 의 것을 그대로 쓴다.</para>
    /// </summary>
    public sealed class EnemyPursuitTests
    {
        private const float Step = 0.1f;

        // ── 추격: 유예 뒤에는 추정 지점까지만 간다 ─────────────────────

        [Test]
        public void Chase_AfterGrace_RunsToPointPredictedFromLastHeading()
        {
            Rig rig = new Rig();
            Vector3 lastSeen = ChaseFleeingTarget(rig);

            Run(rig, rig.Settings.Chase.TrackGraceSeconds + Step);

            Vector3 expected = lastSeen + Vector3.right * (FleeSpeed * rig.Settings.Chase.PredictSeconds);
            AssertNear(expected, rig.Motor.LastDestination, "마지막 위치에서 달아나던 쪽으로 앞선 지점이다");
        }

        [Test]
        public void Chase_AfterGrace_GoalDoesNotFollowMovingTarget()
        {
            // 수용 기준 1.
            Rig rig = new Rig();
            ChaseFleeingTarget(rig);
            rig.Tracker.Active = true;
            rig.Tracker.TrackedPosition = new Vector3(2f, 0f, 5f);
            Run(rig, rig.Settings.Chase.TrackGraceSeconds + Step);
            Vector3 committed = rig.Motor.LastDestination;
            int moves = rig.Motor.MoveToCount;

            for (int i = 0; i < 30; i++)
            {
                rig.Tracker.TrackedPosition += new Vector3(0f, 0f, -1f);
                rig.Brain.Tick(Step);
            }

            Assert.AreEqual(EnemyState.Chase, rig.Brain.State, "사전 조건: 아직 추격 중이다");
            Assert.AreEqual(moves, rig.Motor.MoveToCount, "유예 뒤에는 새 이동 명령이 없다");
            Assert.AreEqual(committed, rig.Motor.LastDestination);
        }

        [Test]
        public void Chase_Prediction_StopsAtWall()
        {
            Rig rig = new Rig();
            ChaseFleeingTarget(rig);
            rig.Motor.Walled = true;
            rig.Motor.WallPoint = new Vector3(3f, 0f, 5f);

            Run(rig, rig.Settings.Chase.TrackGraceSeconds + Step);

            Assert.AreEqual(rig.Motor.WallPoint, rig.Motor.LastDestination, "벽 너머를 목표로 삼지 않는다");
        }

        [Test]
        public void Chase_SightRegainedAfterPrediction_PursuesTargetAgain()
        {
            Rig rig = new Rig();
            ChaseFleeingTarget(rig);
            Run(rig, rig.Settings.Chase.TrackGraceSeconds + 1f);

            Vector3 seen = new Vector3(-4f, 0f, 2f);
            rig.Source.Report(EnemyDetection.Sight(seen));
            rig.Brain.Tick(Step);

            Assert.AreEqual(seen, rig.Motor.LastDestination);
            Assert.IsFalse(rig.Motor.LastBrakeNearDestination, "대상을 직접 쫓을 때는 목적지 제동을 끈다");
        }

        // ── 수색: 마지막 위치 → 도망간 방향 → 주변 ─────────────────────

        [Test]
        public void Search_AfterChase_ChecksLastPosition_ThenFleeDirection_ThenAround()
        {
            Rig rig = new Rig();
            Vector3 lastSeen = ChaseFleeingTarget(rig);
            RunUntilInvestigate(rig);
            AssertNear(lastSeen, rig.Motor.LastDestination, "먼저 마지막 위치를 확인한다");

            rig.Motor.Arrived = true;
            rig.Wander.Active = true;
            rig.Wander.Point = new Vector3(20f, 0f, 20f);
            float interval = rig.Settings.Investigate.WanderIntervalSeconds;

            rig.Brain.Tick(interval);
            Vector3 flee = lastSeen + Vector3.right * rig.Settings.Investigate.FleeSearchDistance;
            AssertNear(flee, rig.Motor.LastDestination, "다음은 도망간 방향이다");

            rig.Brain.Tick(interval);
            Assert.AreEqual(rig.Wander.Point, rig.Motor.LastDestination, "그다음은 주변 지점이다");
            AssertNear(flee, rig.Wander.LastAnchor, "마지막으로 확인한 쪽 주변을 돈다");
        }

        [Test]
        public void Search_NewTrace_DiscardsPendingFleeDirection()
        {
            Rig rig = new Rig();
            ChaseFleeingTarget(rig);
            RunUntilInvestigate(rig);

            Vector3 trace = new Vector3(-7f, 0f, -7f);
            rig.Source.Report(EnemyDetection.Trace(trace));
            rig.Brain.Tick(Step);
            rig.Source.Clear();
            rig.Motor.Arrived = true;
            rig.Brain.Tick(rig.Settings.Investigate.WanderIntervalSeconds);

            Assert.AreEqual(trace, rig.Motor.LastDestination, "새 흔적이 이전 추격의 추정보다 우선한다");
        }

        [Test]
        public void Search_WithInvestigateOverride_SkipsFleeDirection()
        {
            Rig rig = new Rig();
            rig.Brain.SetInvestigateOverride(1f, 2f, 1f, false);
            Vector3 lastSeen = ChaseFleeingTarget(rig);
            RunUntilInvestigate(rig);

            rig.Motor.Arrived = true;
            rig.Brain.Tick(rig.Settings.Investigate.WanderIntervalSeconds);

            AssertNear(lastSeen, rig.Motor.LastDestination, "연출이 정한 배회 범위를 벗어나지 않는다");
        }

        [Test]
        public void Search_WhileWaitingAtPoint_LooksToBothSides()
        {
            Rig rig = new Rig();
            EnterInvestigateByTrace(rig, new Vector3(0f, 0f, 10f));
            rig.Motor.Arrived = true;

            AssertLooksBothWays(rig, 3f);
        }

        // ── 막힘 ─────────────────────────────────────────────────────

        [Test]
        public void Patrol_WithoutProgress_SkipsToNextWaypoint()
        {
            // 수용 기준 2.
            Rig rig = new Rig();
            Vector3[] route = { new Vector3(10f, 0f, 0f), new Vector3(0f, 0f, 10f) };
            rig.Brain.SetPatrolRoute(route, true);

            Run(rig, rig.Settings.Movement.StuckSeconds + 2f * Step);

            Assert.AreEqual(1, rig.Brain.WaypointIndex);
            Assert.AreEqual(route[1], rig.Motor.LastDestination);
        }

        [Test]
        public void Patrol_WithSteadyProgress_KeepsWaypoint()
        {
            Rig rig = new Rig();
            rig.Brain.SetPatrolRoute(new[] { new Vector3(100f, 0f, 0f), new Vector3(0f, 0f, 10f) }, true);

            for (int i = 0; i < 100; i++)
            {
                rig.Motor.CurrentPosition += new Vector3(0.1f, 0f, 0f);
                rig.Brain.Tick(Step);
            }

            Assert.AreEqual(0, rig.Brain.WaypointIndex, "느려도 나아가고 있으면 포기하지 않는다");
        }

        [Test]
        public void Investigate_WithoutProgress_MovesOnToAnotherPoint()
        {
            // 수용 기준 2.
            Rig rig = new Rig();
            EnterInvestigateByTrace(rig, new Vector3(0f, 0f, 10f));
            rig.Motor.CurrentPosition = new Vector3(0f, 0f, 4f);
            rig.Wander.Active = true;
            rig.Wander.Point = new Vector3(2f, 0f, 3f);
            rig.Brain.Tick(Step);

            Run(rig, rig.Settings.Movement.StuckSeconds + 2f * Step);

            Assert.AreEqual(rig.Wander.Point, rig.Motor.LastDestination);
            Assert.AreEqual(rig.Motor.CurrentPosition, rig.Wander.LastAnchor, "닿지 못한 지점이 아니라 지금 자리 주변에서 고른다");
        }

        [Test]
        public void Investigate_StuckWithNowhereToGo_StopsInsteadOfPushing()
        {
            Rig rig = new Rig();
            EnterInvestigateByTrace(rig, new Vector3(0f, 0f, 10f));

            Run(rig, rig.Settings.Movement.StuckSeconds + 2f * Step);

            Assert.AreEqual(1, rig.Motor.SlowToStopCount);
            Assert.AreEqual(EnemyState.Investigate, rig.Brain.State);
        }

        [Test]
        public void Investigate_UnreachableTraceReportedForever_StillReturnsToPatrol()
        {
            // 흔적이 매 틱 보고되면 무감지 타이머가 계속 되돌아간다. 포기하지 않으면 여기서 영원히 멈춘다.
            Rig rig = new Rig();
            rig.Source.Report(EnemyDetection.Trace(new Vector3(0f, 0f, 5f)));
            rig.Brain.Tick(Step);
            Assert.AreEqual(EnemyState.Investigate, rig.Brain.State, "사전 조건: 흔적을 조사하러 간다");

            Run(rig, rig.Settings.Movement.StuckSeconds + rig.Settings.Investigate.GiveUpSeconds + 1f);

            Assert.AreEqual(EnemyState.Patrol, rig.Brain.State);
        }

        // ── 순찰 정지: 두리번거림·대기 편차·감속 ───────────────────────

        [Test]
        public void Patrol_WhileWaiting_LooksToBothSides()
        {
            Rig rig = new Rig();
            SetSettingsField(rig.Settings.Patrol, "_waitSeconds", 5f);
            rig.Brain.SetPatrolRoute(new[] { new Vector3(0f, 0f, 10f) }, true);
            rig.Brain.Tick(Step);
            rig.Motor.Arrived = true;

            AssertLooksBothWays(rig, 3f);
        }

        [TestCase(0f, 0.6f)]
        [TestCase(0.5f, 1f)]
        [TestCase(0.75f, 1.2f)]
        public void Patrol_WaitTime_VariesWithInjectedRandom(float random, float expectedWait)
        {
            // 대기 1초 ± 0.4초.
            Rig rig = new Rig();
            SetSettingsField(rig.Settings.LookAround, "_angle", 0f);
            rig.Brain.SetRandom(new FixedRandom(random));
            rig.Brain.SetPatrolRoute(new[] { new Vector3(5f, 0f, 0f), new Vector3(0f, 0f, 5f) }, true);
            rig.Brain.Tick(Step);
            rig.Motor.Arrived = true;

            rig.Brain.Tick(expectedWait - 0.05f);
            Assert.AreEqual(0, rig.Brain.WaypointIndex, "아직 기다린다");

            rig.Brain.Tick(0.1f);
            Assert.AreEqual(1, rig.Brain.WaypointIndex, "대기가 끝나면 떠난다");
        }

        [Test]
        public void RandomSequence_SameSeed_RepeatsSameValuesInRange()
        {
            EnemyRandomSequence first = new EnemyRandomSequence(42);
            EnemyRandomSequence second = new EnemyRandomSequence(42);

            for (int i = 0; i < 200; i++)
            {
                float value = first.Next01();
                Assert.AreEqual(value, second.Next01());
                Assert.That(value, NUnit.Framework.Is.InRange(0f, 0.9999999f));
            }
        }

        [Test]
        public void Patrol_AtRouteEnd_SlowsDownInsteadOfHaltingInstantly()
        {
            Rig rig = new Rig();
            rig.Brain.SetPatrolRoute(new List<Vector3>(), true);

            rig.Brain.Tick(Step);

            Assert.AreEqual(1, rig.Motor.SlowToStopCount);
        }

        [Test]
        public void Alert_Enter_StillHaltsInstantly()
        {
            Rig rig = new Rig();
            rig.Source.Report(EnemyDetection.Contact(new Vector3(1f, 0f, 0f)));

            rig.Brain.Tick(Step);

            Assert.AreEqual(1, rig.Motor.StopCount, "사전 조건: 정지 명령이 나갔다");
            Assert.AreEqual(0, rig.Motor.SlowToStopCount, "하울링은 딱 멈춰 선다");
        }

        // ── 닿을 수 없는 대상 ─────────────────────────────────────────

        [Test]
        public void Unreachable_WatchesFromNearestPoint_ThenSearches()
        {
            Rig rig = new Rig();
            EnterChase(rig, DuctTarget);
            MakeUnreachable(rig);
            rig.Motor.Arrived = true;

            rig.Brain.Tick(Step);
            Assert.AreEqual(FloorBelowDuct, rig.Motor.LastDestination, "갈 수 있는 가장 가까운 지점으로 간다");
            Assert.AreEqual(DuctTarget, rig.Motor.LastFaceTarget, "대상 쪽을 본다");

            Run(rig, rig.Settings.Chase.UnreachableWatchSeconds + Step);
            Assert.AreEqual(EnemyState.Investigate, rig.Brain.State, "지켜본 뒤 수색으로 넘어간다");
        }

        [Test]
        public void Unreachable_WhileStillVisible_DoesNotIssueEndlessMoves()
        {
            // 수용 기준 3. 대상이 1분 내내 덕트 안에 보인다.
            Rig rig = new Rig();
            EnterChase(rig, DuctTarget);
            MakeUnreachable(rig);
            rig.Motor.Arrived = true;
            int before = rig.Motor.MoveToCount;

            Run(rig, 60f);

            Assert.LessOrEqual(rig.Motor.MoveToCount - before, 2, "지켜볼 지점으로 한 번, 수색 시작으로 한 번뿐이다");
            Assert.AreEqual(EnemyState.Patrol, rig.Brain.State, "수색을 마치면 순찰로 돌아간다");
        }

        [Test]
        public void Unreachable_NeverArriving_StillGivesUp()
        {
            Rig rig = new Rig();
            EnterChase(rig, DuctTarget);
            MakeUnreachable(rig);

            Run(rig, rig.Settings.Chase.UnreachableWatchSeconds + rig.Settings.Chase.LoseSightSeconds + Step);

            Assert.AreEqual(EnemyState.Investigate, rig.Brain.State);
        }

        [Test]
        public void Unreachable_TargetBecomesReachable_ReactsAgain()
        {
            Rig rig = new Rig();
            EnterChase(rig, DuctTarget);
            MakeUnreachable(rig);
            rig.Motor.Arrived = true;
            Run(rig, rig.Settings.Chase.UnreachableWatchSeconds + 1f);
            Assert.AreEqual(EnemyState.Investigate, rig.Brain.State, "사전 조건: 포기하고 수색 중이다");

            rig.Motor.Reachable = true;
            Run(rig, 0.5f);

            Assert.AreEqual(EnemyState.Chase, rig.Brain.State, "바닥으로 내려오면 바로 다시 쫓는다");
        }

        [Test]
        public void Reachability_SingleMissWhileChasing_KeepsChasingTheTarget()
        {
            Rig rig = new Rig();
            EnterChase(rig, DuctTarget);
            RunUntilReachChecked(rig);

            MakeUnreachable(rig);
            RunUntilReachChecked(rig);

            Assert.AreEqual(DuctTarget, rig.Motor.LastDestination, "한 번의 실패로 지켜보기로 넘어가지 않는다");
        }

        [Test]
        public void Reachability_MissesAlternatingWithHits_NeverStopsChasing()
        {
            // 경계선에 선 대상: 판정이 번갈아 뒤집힌다.
            Rig rig = new Rig();
            EnterChase(rig, DuctTarget);
            RunUntilReachChecked(rig);
            rig.Motor.Destinations.Clear();

            for (int i = 0; i < 6; i++)
            {
                MakeUnreachable(rig);
                RunUntilReachChecked(rig);
                rig.Motor.Reachable = true;
                RunUntilReachChecked(rig);
            }

            CollectionAssert.DoesNotContain(rig.Motor.Destinations, FloorBelowDuct);
        }

        [Test]
        public void Reachability_TwoMissesInARow_WatchesFromNearestPoint()
        {
            Rig rig = new Rig();
            EnterChase(rig, DuctTarget);
            RunUntilReachChecked(rig);

            MakeUnreachable(rig);
            RunUntilReachChecked(rig);
            RunUntilReachChecked(rig);

            Assert.AreEqual(FloorBelowDuct, rig.Motor.LastDestination);
        }

        [Test]
        public void Reachability_SingleHitWhileBlocked_ChasesAgainAtOnce()
        {
            Rig rig = new Rig();
            EnterChase(rig, DuctTarget);
            MakeUnreachable(rig);
            RunUntilReachChecked(rig);
            Assert.AreEqual(FloorBelowDuct, rig.Motor.LastDestination, "사전 조건: 첫 판정은 바로 믿는다");

            rig.Motor.Reachable = true;
            RunUntilReachChecked(rig);

            Assert.AreEqual(DuctTarget, rig.Motor.LastDestination);
        }

        [Test]
        public void Unreachable_Tick_DoesNotAllocate()
        {
            Rig rig = new Rig();
            rig.Motor.RecordCalls = false;
            EnterChase(rig, DuctTarget);
            MakeUnreachable(rig);
            rig.Motor.Arrived = true;
            Run(rig, 1f);

            EnemyBrain brain = rig.Brain;
            Assert.That(delegate { brain.Tick(Step); }, ConstraintIs.Not.AllocatingGCMemory());
        }

        [Test]
        public void LookAround_Tick_DoesNotAllocate()
        {
            Rig rig = new Rig();
            rig.Motor.RecordCalls = false;
            rig.Brain.SetRandom(new EnemyRandomSequence(7));
            rig.Brain.SetPatrolRoute(null, false);
            Run(rig, 1f);

            EnemyBrain brain = rig.Brain;
            Assert.That(delegate { brain.Tick(Step); }, ConstraintIs.Not.AllocatingGCMemory());
        }

        // ── 조립 도우미 ─────────────────────────────────────────────

        private const float FleeSpeed = 3f;

        private static readonly Vector3 DuctTarget = new Vector3(4f, 3f, 4f);
        private static readonly Vector3 FloorBelowDuct = new Vector3(4f, 0f, 4f);

        private static void MakeUnreachable(Rig rig)
        {
            rig.Motor.Reachable = false;
            rig.Motor.NearestReachable = FloorBelowDuct;
        }

        /// <summary>두뇌가 도달 가능 여부를 다음에 한 번 더 물을 때까지 시간을 흘린다.</summary>
        private static void RunUntilReachChecked(Rig rig)
        {
            int before = rig.Motor.CanReachCount;

            for (int i = 0; i < 20 && rig.Motor.CanReachCount == before; i++)
            {
                rig.Brain.Tick(Step);
            }

            Assert.AreEqual(before + 1, rig.Motor.CanReachCount, "사전 조건: 도달 판정을 한 번 물었다");
        }

        /// <summary>+x 로 달아나는 대상을 쫓다가 시야를 잃는다. 마지막으로 본 좌표를 돌려준다.</summary>
        private static Vector3 ChaseFleeingTarget(Rig rig)
        {
            Vector3 seen = new Vector3(0f, 0f, 5f);
            EnterChase(rig, seen);

            // 속도는 평활해서 재므로 실제 속도에 수렴할 만큼 본다.
            for (int i = 0; i < 15; i++)
            {
                seen += Vector3.right * (FleeSpeed * Step);
                rig.Source.Report(EnemyDetection.Sight(seen));
                rig.Brain.Tick(Step);
            }

            rig.Source.Clear();
            return seen;
        }

        private static void EnterChase(Rig rig, Vector3 seen)
        {
            rig.Source.Report(EnemyDetection.Sight(seen));
            rig.Brain.Tick(Step);
            rig.Brain.Tick(Step);
            Assert.AreEqual(EnemyState.Chase, rig.Brain.State, "사전 조건: Chase 진입");
        }

        private static void EnterInvestigateByTrace(Rig rig, Vector3 trace)
        {
            rig.Source.Report(EnemyDetection.Trace(trace));
            rig.Brain.Tick(Step);
            rig.Source.Clear();
            Assert.AreEqual(EnemyState.Investigate, rig.Brain.State, "사전 조건: Investigate 진입");
        }

        private static void RunUntilInvestigate(Rig rig)
        {
            for (int i = 0; i < 60 && rig.Brain.State == EnemyState.Chase; i++)
            {
                rig.Brain.Tick(Step);
            }

            Assert.AreEqual(EnemyState.Investigate, rig.Brain.State, "사전 조건: 시야를 잃고 수색에 들어갔다");
        }

        private static void Run(Rig rig, float seconds)
        {
            int ticks = Mathf.CeilToInt(seconds / Step - 0.001f);
            for (int i = 0; i < ticks; i++)
            {
                rig.Brain.Tick(Step);
            }
        }

        private static void AssertLooksBothWays(Rig rig, float seconds)
        {
            bool left = false;
            bool right = false;
            int ticks = Mathf.CeilToInt(seconds / Step);

            // 다음 지점으로 떠나지 않게 배회 지점은 주지 않는다. 정면은 +z 다.
            for (int i = 0; i < ticks; i++)
            {
                rig.Brain.Tick(Step);
                left |= rig.Motor.LastFaceTarget.x < rig.Motor.CurrentPosition.x - 0.1f;
                right |= rig.Motor.LastFaceTarget.x > rig.Motor.CurrentPosition.x + 0.1f;
            }

            Assert.IsTrue(left && right, "멈춰 있는 동안 좌우를 모두 살핀다");
        }

        private static void AssertNear(Vector3 expected, Vector3 actual, string message)
        {
            Assert.Less(Vector3.Distance(expected, actual), 0.05f, message + " 기대 " + expected + " 실제 " + actual);
        }

        private static void SetSettingsField(object group, string fieldName, float value)
        {
            FieldInfo field = group.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(field, group.GetType().Name + " 에서 필드를 찾지 못했다: " + fieldName);
            field.SetValue(group, value);
        }

        private sealed class FixedRandom : IEnemyRandom
        {
            private readonly float _value;

            public FixedRandom(float value)
            {
                _value = value;
            }

            public float Next01()
            {
                return _value;
            }
        }

        private sealed class Rig
        {
            public readonly EnemySettings Settings = new EnemySettings();
            public readonly FakeMotor Motor = new FakeMotor();
            public readonly SpyAlertChannel Alert = new SpyAlertChannel();
            public readonly FakePerceptionSource Source = new FakePerceptionSource();
            public readonly FakeTargetTracker Tracker = new FakeTargetTracker();
            public readonly FakeWanderPointProvider Wander = new FakeWanderPointProvider();
            public readonly EnemyBrain Brain;

            public Rig()
            {
                List<IEnemyPerceptionSource> sources = new List<IEnemyPerceptionSource>(1);
                sources.Add(Source);
                Brain = new EnemyBrain(Settings, Motor, sources, Alert, Tracker, Wander);
            }
        }
    }
}
