using System.Collections.Generic;
using NUnit.Framework;
using Pawntom.Enemy.Core;
using UnityEngine;

namespace Pawntom.Enemy.Tests
{
    /// <summary>
    /// 브루투스가 문을 다루는 규칙: 길이 지나는 문 찾기, 순찰 중 열기, 추격 중 3회 충돌 뒤 부수기, 부수는 동안 추격 유지.
    /// </summary>
    public sealed class EnemyDoorTests
    {
        private const float Step = 1f / 64f;

        // ── 길이 지나는 문 ─────────────────────────────────────────

        [Test]
        [Description("꺾인 길에서 처음 만나는 닫힌 문과 지나는 방향을 찾는다")]
        public void Route_FindsFirstClosedDoor_AlongBentPath()
        {
            FakeDoor near = new FakeDoor(new Vector3(0f, 0f, 5f), Vector3.forward);
            FakeDoor far = new FakeDoor(new Vector3(8f, 0f, 10f), Vector3.right);
            Vector3[] path = { Vector3.zero, new Vector3(1f, 0f, 10f), new Vector3(20f, 0f, 10f) };

            EnemyDoorCrossing crossing;
            Assert.IsTrue(EnemyDoorRoute.TryFindFirstClosed(path, path.Length, new List<IEnemyDoorway> { far, near }, out crossing));
            Assert.AreSame(near, crossing.Door, "목록 순서가 아니라 길 순서다");
            Assert.AreEqual(5f, crossing.Point.z, 0.001f);
            Assert.AreEqual(Vector3.forward, crossing.Direction);

            near.Passable = true;
            Assert.IsTrue(EnemyDoorRoute.TryFindFirstClosed(path, path.Length, new List<IEnemyDoorway> { far, near }, out crossing));
            Assert.AreSame(far, crossing.Door, "열린 문은 건너뛴다");
        }

        [Test]
        [Description("반대로 지나가면 방향도 반대다. 문 옆 벽을 지나는 길은 그 문을 지나는 것이 아니다")]
        public void Route_DirectionFollowsTravel_AndIgnoresDoorsBesideThePath()
        {
            FakeDoor door = new FakeDoor(new Vector3(0f, 0f, 5f), Vector3.forward);
            Vector3[] back = { new Vector3(0f, 0f, 9f), Vector3.zero };
            Vector3[] beside = { new Vector3(6f, 0f, 0f), new Vector3(6f, 0f, 9f) };
            List<IEnemyDoorway> doors = new List<IEnemyDoorway> { door };

            EnemyDoorCrossing crossing;
            Assert.IsTrue(EnemyDoorRoute.TryFindFirstClosed(back, 2, doors, out crossing));
            Assert.AreEqual(Vector3.back, crossing.Direction);
            Assert.IsFalse(EnemyDoorRoute.TryFindFirstClosed(beside, 2, doors, out crossing));
        }

        [Test]
        [Description("서는 자리는 문에서 정한 거리만큼 앞이고, 문틀 쪽으로 치우치지 않는다")]
        public void StandPoint_IsInFrontOfTheLeaf()
        {
            FakeDoor door = new FakeDoor(new Vector3(0f, 0f, 5f), Vector3.forward);
            EnemyDoorCrossing crossing = new EnemyDoorCrossing
            {
                Door = door, Point = new Vector3(2.9f, 0f, 5f), Direction = Vector3.forward
            };

            Vector3 stand = EnemyDoorRoute.StandPoint(crossing, 1.45f, 0.9f);
            Assert.AreEqual(3.55f, stand.z, 0.001f);
            Assert.AreEqual(2.1f, stand.x, 0.001f, "폭 6m 문에서 몸 반지름만큼 안쪽");
        }

        // ── 순찰: 열고 지나간다 ───────────────────────────────────

        [Test]
        [Description("순찰 중에는 문 앞까지 걸어가다가 다가가면 열고, 부수지 않는다. 열리면 원래 목적지로 간다")]
        public void Patrol_OpensDoorOnTheWay_AndWalksOn()
        {
            DoorRig rig = new DoorRig(false);
            rig.Motor.MoveTo(rig.Goal, 2.8f);
            Assert.AreEqual(3.55f, rig.Inner.LastDestination.z, 0.001f, "먼저 문 앞까지만 간다");
            Assert.IsFalse(rig.Motor.HasArrived);

            rig.Tick(0.5f);
            Assert.AreEqual(0, rig.Door.OpenCount, "멀리서 미리 열지 않는다");

            rig.Inner.CurrentPosition = new Vector3(0f, 0f, 2.5f);
            rig.Tick(0.1f);
            Assert.Greater(rig.Door.OpenCount, 0);
            Assert.AreEqual(0, rig.Door.Hits);

            rig.Door.Passable = true;
            rig.Tick(0.2f);
            Assert.AreEqual(rig.Goal, rig.Inner.LastDestination, "문이 열리면 멈추지 않고 목적지로 간다");
        }

        // ── 추격: 세 번 들이받아 부순다 ────────────────────────────

        [Test]
        [Description("추격 중 닫힌 문 앞에서 0.55초, 1.55초, 2.55초에 한 번씩 세 번 들이받고 부순 뒤 이어서 쫓는다")]
        public void Chase_HitsDoorThreeTimes_ThenBreaksThrough()
        {
            DoorRig rig = new DoorRig(true);
            rig.Motor.MoveTo(rig.Goal, 4.6f);
            rig.Inner.CurrentPosition = new Vector3(0f, 0f, 3.55f);
            rig.Tick(Step);
            Assert.IsTrue(rig.Motor.IsBusyAtDoor);
            Assert.AreSame(rig.Door, rig.Motor.BreachingDoor);
            Assert.AreEqual(1, rig.Inner.StopCount, "들이받는 동안 걷지 않는다");

            rig.Tick(0.5f);
            Assert.AreEqual(0, rig.Door.Hits, "몸을 뒤로 젖혔다가 부딪친다");
            rig.Tick(0.1f);
            Assert.AreEqual(1, rig.Door.Hits);
            rig.Tick(1f);
            Assert.AreEqual(2, rig.Door.Hits);
            Assert.IsTrue(rig.Motor.IsBusyAtDoor);
            rig.Tick(1f);
            Assert.AreEqual(3, rig.Door.Hits);
            Assert.IsTrue(rig.Door.Passable, "사전 조건: 세 번이면 부서지는 문");
            Assert.IsFalse(rig.Motor.IsBusyAtDoor);
            Assert.AreEqual(rig.Goal, rig.Inner.LastDestination);
            Assert.AreEqual(0, rig.Door.OpenCount, "쫓을 때는 얌전히 열지 않는다");
        }

        [Test]
        [Description("부수는 중에 문이 열리거나 추격이 끝나면 바로 그만둔다")]
        public void Chase_StopsHitting_WhenDoorOpensOrChaseEnds()
        {
            DoorRig opened = new DoorRig(true);
            opened.ReachDoor();
            opened.Tick(0.6f);
            opened.Door.Passable = true;
            opened.Tick(1.2f);
            Assert.AreEqual(1, opened.Door.Hits);
            Assert.IsFalse(opened.Motor.IsBusyAtDoor);

            DoorRig ended = new DoorRig(true);
            ended.ReachDoor();
            ended.Tick(0.6f);
            ended.Breaching = false;
            ended.Tick(Step);
            Assert.IsFalse(ended.Motor.IsBusyAtDoor);
        }

        [Test]
        [Description("부수는 중에 대상이 이쪽으로 돌아 나오면 문을 버리고 대상에게 간다")]
        public void Chase_LeavesDoor_WhenPreyComesBackAround()
        {
            DoorRig rig = new DoorRig(true);
            rig.ReachDoor();
            rig.Tick(0.3f);

            Vector3 thisSide = new Vector3(4f, 0f, 1f);
            rig.Motor.MoveTo(thisSide, 4.6f);
            rig.Tick(0.6f);
            Assert.IsFalse(rig.Motor.IsBusyAtDoor);
            Assert.AreEqual(thisSide, rig.Inner.LastDestination);
        }

        [Test]
        [Description("문이 막고 있어도 부수면 닿으므로 갈 수 없는 곳이 아니다")]
        public void CanReach_AsksTheRouteThatIgnoresDoors()
        {
            DoorRig rig = new DoorRig(true);
            rig.Inner.Reachable = false;
            Vector3 nearest;
            Assert.IsTrue(rig.Motor.CanReach(rig.Goal, out nearest));
        }

        // ── 두뇌: 부수는 동안 포기하지 않는다 ─────────────────────

        [Test]
        [Description("문을 부수는 동안에는 놓친 시간을 세지 않고, 부순 뒤 실제 위치를 다시 쫓는다")]
        public void Brain_KeepsChasing_WhileBreakingDoor()
        {
            EnemySettings settings = new EnemySettings();
            FakeMotor motor = new FakeMotor();
            FakePerceptionSource source = new FakePerceptionSource();
            FakeTargetTracker tracker = new FakeTargetTracker();
            EnemyBrain brain = new EnemyBrain(
                settings, motor, new List<IEnemyPerceptionSource> { source }, new SpyAlertChannel(), tracker,
                new FakeWanderPointProvider(), new DirectChaseEngagementPolicy());

            source.Report(EnemyDetection.Sight(new Vector3(0f, 0f, 6f)));
            brain.Tick(0.1f);
            Assert.AreEqual(EnemyState.Chase, brain.State, "사전 조건: 추격 중");

            source.Clear();
            motor.BusyAtDoor = true;
            tracker.Active = true;
            tracker.TrackedPosition = new Vector3(0f, 0f, 15f);

            for (int i = 0; i < 80; i++)
            {
                brain.Tick(0.1f); // 8초 — 보통이면 5초에 포기한다
            }

            Assert.AreEqual(EnemyState.Chase, brain.State);

            motor.BusyAtDoor = false;
            brain.Tick(0.1f);
            Assert.AreEqual(tracker.TrackedPosition, motor.LastDestination, "부순 직후에는 달아난 쪽을 안다");
        }

        // ── 맵 전체 순찰 ───────────────────────────────────────────

        [Test]
        [Description("반경이 크면 맵 전체를 고르게 덮는다. 어느 자리에서도 가까운 순찰 지점이 있다")]
        public void WidePatrol_LeavesNoLargeGap()
        {
            List<Vector3> points = new List<Vector3>();

            for (int seed = 1; seed <= 10; seed++)
            {
                EnemyPatrolArea.FillCandidates(Vector3.zero, 100f, new EnemyRandomSequence(seed), points);

                for (float x = -60f; x <= 60f; x += 10f)
                {
                    for (float z = -60f; z <= 60f; z += 10f)
                    {
                        float nearest = float.MaxValue;

                        for (int i = 0; i < points.Count; i++)
                        {
                            nearest = Mathf.Min(nearest, Vector3.Distance(points[i], new Vector3(x, 0f, z)));
                        }

                        Assert.Less(nearest, 14f, "씨앗 " + seed + " 자리 " + x + "," + z);
                    }
                }
            }
        }

        // ── 도구 ───────────────────────────────────────────────────

        private sealed class DoorRig
        {
            public readonly FakeMotor Inner = new FakeMotor();
            public readonly FakeDoor Door = new FakeDoor(new Vector3(0f, 0f, 5f), Vector3.forward);
            public readonly Vector3 Goal = new Vector3(0f, 0f, 12f);
            public readonly DoorwayEnemyMotor Motor;
            public bool Breaching;

            public DoorRig(bool breaching)
            {
                Breaching = breaching;
                Motor = new DoorwayEnemyMotor(Inner, new StraightRouter(Door), new EnemyDoorSettings(), () => Breaching);
            }

            public void ReachDoor()
            {
                Motor.MoveTo(Goal, 4.6f);
                Inner.CurrentPosition = new Vector3(0f, 0f, 3.55f);
                Motor.Tick(Step);
                Assert.IsTrue(Motor.IsBusyAtDoor, "사전 조건: 문 앞에서 부수기 시작");
            }

            public void Tick(float seconds)
            {
                for (float t = 0f; t < seconds - 0.0001f; t += Step)
                {
                    Motor.Tick(Step);
                }
            }
        }

        private sealed class FakeDoor : IEnemyDoorway
        {
            public bool Passable;
            public int OpenCount;
            public int Hits;

            public FakeDoor(Vector3 center, Vector3 through)
            {
                Center = center;
                Through = through;
            }

            public bool IsPassable
            {
                get { return Passable; }
            }

            public Vector3 Center { get; private set; }

            public Vector3 Through { get; private set; }

            public float HalfWidth
            {
                get { return 3f; }
            }

            public void OpenForEnemy()
            {
                OpenCount++;
            }

            public void TakeBreachHit()
            {
                Hits++;
                Passable = Hits >= 3;
            }
        }

        /// <summary>빈 들판에 문 하나만 있는 길 찾기.</summary>
        private sealed class StraightRouter : IEnemyDoorRouter
        {
            private readonly List<IEnemyDoorway> _doors = new List<IEnemyDoorway>();
            private readonly Vector3[] _corners = new Vector3[2];

            public StraightRouter(IEnemyDoorway door)
            {
                _doors.Add(door);
            }

            public bool TryFindFirstClosed(Vector3 from, Vector3 to, out EnemyDoorCrossing crossing)
            {
                _corners[0] = from;
                _corners[1] = to;
                return EnemyDoorRoute.TryFindFirstClosed(_corners, 2, _doors, out crossing);
            }

            public bool CanReach(Vector3 from, Vector3 target, out Vector3 nearest)
            {
                nearest = target;
                return true;
            }
        }
    }
}
