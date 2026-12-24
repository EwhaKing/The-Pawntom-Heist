using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using Pawntom.Enemy.Adapters;
using Pawntom.Enemy.Authoring;
using Pawntom.Enemy.Core;
using UnityEngine;
using UnityEngine.TestTools.Constraints;
using ConstraintIs = UnityEngine.TestTools.Constraints.Is;

namespace Pawntom.Enemy.Tests
{
    /// <summary>
    /// 벽이 적의 시야·접촉 감지를 막는가. 실제 콜라이더와 레이로 확인한다(차폐는 물리 질의 자체가 규칙이다).
    /// 다른 씬 콜라이더와 섞이지 않게 원점에서 먼 곳에 놓는다.
    /// EditMode 에서는 Awake·OnEnable 이 자동으로 돌지 않아 리플렉션으로 부른다.
    /// </summary>
    public sealed class EnemySightOcclusionTests
    {
        private static readonly Vector3 Base = new Vector3(5000f, 500f, 5000f);

        // K-9 프리팹: 눈은 바닥에서 1.5m, 몸보다 0.5m 앞.
        private static readonly Vector3 Body = Base + new Vector3(0f, 1f, 0f);
        private static readonly Vector3 Eye = Base + new Vector3(0f, 1.5f, 0.5f);

        private readonly List<GameObject> _spawned = new List<GameObject>(8);

        [SetUp]
        public void SetUp()
        {
            ResetRegistries();
        }

        [TearDown]
        public void TearDown()
        {
            ResetRegistries();

            for (int i = 0; i < _spawned.Count; i++)
            {
                if (_spawned[i] != null)
                {
                    UnityEngine.Object.DestroyImmediate(_spawned[i]);
                }
            }

            _spawned.Clear();
        }

        // ── 판정 ──

        [Test]
        public void IsBlocked_NothingBetween_ReturnsFalse()
        {
            EnableOcclusion();
            Transform target = Target(4f);

            Assert.IsFalse(Blocked(target));
        }

        [Test]
        public void IsBlocked_FullHeightWall_ReturnsTrue()
        {
            EnableOcclusion();
            Transform target = Target(4f);
            Box(new Vector3(0f, 1.5f, 2f), new Vector3(4f, 3f, 0.5f));

            Assert.IsTrue(Blocked(target));
        }

        [Test]
        public void IsBlocked_WallButNoComponentInScene_ReturnsFalse()
        {
            Transform target = Target(4f);
            Box(new Vector3(0f, 1.5f, 2f), new Vector3(4f, 3f, 0.5f));

            Assert.IsFalse(Blocked(target), "컴포넌트를 두지 않은 씬(튜토리얼)은 예전 그대로다");
        }

        [Test]
        public void IsBlocked_ComponentDisabled_ReturnsFalse()
        {
            EnemySightOcclusion occlusion = EnableOcclusion();
            Transform target = Target(4f);
            Box(new Vector3(0f, 1.5f, 2f), new Vector3(4f, 3f, 0.5f));
            Invoke(occlusion, "OnDisable");

            Assert.IsFalse(Blocked(target));
        }

        [Test]
        public void IsBlocked_LowWall_ReturnsFalseBecauseUpperBodyShows()
        {
            EnableOcclusion();
            Transform target = Target(4f);

            // 대상 바로 앞 0.8m 높이: 다리(0.4m)는 가리고 상체(1.2m)는 보인다.
            Box(new Vector3(0f, 0.4f, 3f), new Vector3(4f, 0.8f, 0.5f));

            Assert.IsFalse(Blocked(target));
        }

        [Test]
        public void IsBlocked_OnlyTargetsOwnColliders_ReturnsFalse()
        {
            EnableOcclusion();
            Transform target = Target(4f);
            GameObject shield = Box(new Vector3(0f, 1f, 3.5f), new Vector3(1f, 2f, 0.2f));
            shield.transform.SetParent(target, true);

            Assert.IsFalse(Blocked(target));
        }

        [Test]
        public void IsBlocked_OtherPlayerBetween_ReturnsFalse()
        {
            EnableOcclusion();
            Transform target = Target(4f);
            Target(2f);

            Assert.IsFalse(Blocked(target));
        }

        [Test]
        public void IsBlocked_OtherEnemyBetween_ReturnsFalse()
        {
            EnableOcclusion();
            Transform target = Target(4f);
            NewAgent(Base + new Vector3(0f, 1f, 2f)).gameObject.AddComponent<BoxCollider>().size = new Vector3(2f, 3f, 0.5f);

            Assert.IsFalse(Blocked(target));
        }

        [Test]
        public void IsBlocked_TriggerBetween_ReturnsFalse()
        {
            EnableOcclusion();
            Transform target = Target(4f);
            Box(new Vector3(0f, 1.5f, 2f), new Vector3(4f, 3f, 0.5f)).GetComponent<BoxCollider>().isTrigger = true;

            Assert.IsFalse(Blocked(target));
        }

        [Test]
        public void IsBlocked_EyeInsideWall_ReturnsTrue()
        {
            EnableOcclusion();
            Transform target = Target(1.4f);

            // 벽에 붙어 서서 눈(z 0.5)이 벽(z 0.4~0.9) 속에 들어간 자세.
            Box(new Vector3(0f, 1.5f, 0.65f), new Vector3(4f, 3f, 0.5f));

            Assert.IsTrue(Blocked(target));
        }

        [Test]
        public void IsBlocked_WithWall_DoesNotAllocate()
        {
            EnableOcclusion();
            Transform target = Target(4f);
            Box(new Vector3(0f, 1.5f, 2f), new Vector3(4f, 3f, 0.5f));
            Blocked(target);

            Assert.That(delegate { EnemySightOcclusion.IsBlocked(Body, Eye, target); }, ConstraintIs.Not.AllocatingGCMemory());
        }

        // ── 감지 소스 ──

        [TestCase(true, false)]
        [TestCase(false, true)]
        public void Sight_WallBetween_DetectsOnlyWithoutOcclusion(bool occlusion, bool detected)
        {
            if (occlusion)
            {
                EnableOcclusion();
            }

            SightPerceptionSource source = NewSource<SightPerceptionSource>(Target(4f));
            Box(new Vector3(0f, 1.5f, 2f), new Vector3(4f, 3f, 0.5f));

            Assert.AreEqual(detected, source.TryDetect(out _));
        }

        [TestCase(true, false)]
        [TestCase(false, true)]
        public void Contact_WallBetween_DetectsOnlyWithoutOcclusion(bool occlusion, bool detected)
        {
            if (occlusion)
            {
                EnableOcclusion();
            }

            // 접촉 거리 안(피벗이 1m 높이라 수평 0.9m)에서 얇은 벽을 사이에 둔다.
            ContactPerceptionSource source = NewSource<ContactPerceptionSource>(Target(0.9f));
            Box(new Vector3(0f, 1.5f, 0.6f), new Vector3(4f, 3f, 0.1f));

            Assert.AreEqual(detected, source.TryDetect(out _));
        }

        [Test]
        public void Sight_NearestBehindWall_ReportsVisibleFartherTarget()
        {
            EnableOcclusion();
            Transform hidden = Target(2f);
            Transform visible = Target(4f);
            visible.position += Vector3.right * 2f;
            Physics.SyncTransforms();
            SightPerceptionSource source = NewSource<SightPerceptionSource>(hidden, visible);
            Box(new Vector3(0f, 1.5f, 1.5f), new Vector3(0.6f, 3f, 0.2f));

            source.TryDetect(out EnemyDetection detection);

            Assert.AreEqual(visible.position, detection.Position);
        }

        // ── 본부 안의 플레이어(C) ──

        [Test]
        public void Sight_NearestInsideSafeZone_ReportsPlayerOutside()
        {
            Transform inside = Target(2f);
            Transform outside = Target(4f);
            SafeZone(inside.position);
            SightPerceptionSource source = NewSource<SightPerceptionSource>(inside, outside);

            source.TryDetect(out EnemyDetection detection);

            Assert.AreEqual(outside.position, detection.Position);
        }

        [Test]
        public void Contact_NearestInsideSafeZone_ReportsPlayerOutside()
        {
            Transform inside = Target(0.3f);
            Transform outside = Target(-0.9f);
            SafeZone(inside.position);
            ContactPerceptionSource source = NewSource<ContactPerceptionSource>(inside, outside);

            source.TryDetect(out EnemyDetection detection);

            Assert.AreEqual(outside.position, detection.Position);
        }

        // ── 조립 도우미 ──

        private static bool Blocked(Transform target)
        {
            return EnemySightOcclusion.IsBlocked(Body, Eye, target);
        }

        private EnemySightOcclusion EnableOcclusion()
        {
            EnemySightOcclusion occlusion = New("Occlusion", Base).AddComponent<EnemySightOcclusion>();
            Invoke(occlusion, "OnEnable");
            return occlusion;
        }

        /// <summary>적 앞 <paramref name="z"/>m 에 선 플레이어. 피벗은 발이다.</summary>
        private Transform Target(float z)
        {
            GameObject player = New("Player", Base + new Vector3(0f, 0f, z));
            CharacterController body = player.AddComponent<CharacterController>();
            body.center = new Vector3(0f, 0.9f, 0f);
            body.height = 1.8f;
            body.radius = 0.25f;
            Physics.SyncTransforms();
            return player.transform;
        }

        private GameObject Box(Vector3 offset, Vector3 size)
        {
            GameObject box = New("Box", Base + offset);
            box.AddComponent<BoxCollider>().size = size;
            Physics.SyncTransforms();
            return box;
        }

        private void SafeZone(Vector3 feet)
        {
            GameObject zone = New("SafeZone", feet);
            BoxCollider box = zone.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = new Vector3(0.6f, 2f, 0.6f);
            EnemySafeZone safe = zone.AddComponent<EnemySafeZone>();
            typeof(EnemySafeZone).GetField("carveNavMesh", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(safe, false);
            Invoke(safe, "Awake");
            Invoke(safe, "OnEnable");
            Physics.SyncTransforms();
        }

        private T NewSource<T>(params Transform[] targets) where T : EnemyPerceptionSourceBehaviour
        {
            EnemyAgent agent = NewAgent(Body);
            GameObject eye = New("Eye", Eye);
            eye.transform.SetParent(agent.transform, true);

            SightPerceptionSource sight = agent.gameObject.AddComponent<SightPerceptionSource>();
            typeof(SightPerceptionSource).GetField("_eye", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(sight, eye.transform);
            Invoke(sight, "Awake");

            T source = sight as T;

            if (source == null)
            {
                source = agent.gameObject.AddComponent<T>();
                Invoke(source, "Awake");
            }

            source.Configure(new EnemySettings(), new FixedTargets(targets));
            return source;
        }

        private EnemyAgent NewAgent(Vector3 position)
        {
            // 비활성으로 두면 NavMesh 가 없다는 경고 없이 조립된다. 콜라이더는 활성이어야 하므로 내비 에이전트만 끈다.
            GameObject enemy = New("Enemy", position);
            enemy.SetActive(false);
            EnemyAgent agent = enemy.AddComponent<EnemyAgent>();
            enemy.GetComponent<UnityEngine.AI.NavMeshAgent>().enabled = false;
            enemy.SetActive(true);
            return agent;
        }

        private GameObject New(string name, Vector3 position)
        {
            GameObject created = new GameObject("OcclusionTest_" + name);
            created.transform.position = position;
            _spawned.Add(created);
            return created;
        }

        private static void ResetRegistries()
        {
            InvokeStatic(typeof(EnemySightOcclusion), "ResetStatics");
            InvokeStatic(typeof(EnemySafeZone), "ResetStatics");
            InvokeStatic(typeof(EnemyBlindZone), "ResetStatics");
        }

        private static void Invoke(object instance, string method)
        {
            instance.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(instance, null);
        }

        private static void InvokeStatic(System.Type type, string method)
        {
            type.GetMethod(method, BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null);
        }

        private sealed class FixedTargets : IEnemyTargetProvider
        {
            private readonly Transform[] _targets;

            public FixedTargets(Transform[] targets)
            {
                _targets = targets;
            }

            public IReadOnlyList<Transform> Targets
            {
                get { return _targets; }
            }
        }
    }
}
