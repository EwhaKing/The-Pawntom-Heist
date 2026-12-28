using System.Collections.Generic;
using NUnit.Framework;
using Pawntom.Enemy.Core;
using UnityEngine;

namespace Pawntom.Enemy.Tests
{
    public sealed class EnemyContactDamageTests
    {
        // EnemyAttackSettings 기본값: 피해 20, 거리 1.5, 간격 1초
        private static List<EnemyAttacker> One(Vector3 position)
        {
            return new List<EnemyAttacker> { new EnemyAttacker(position, 1.5f, 20f, 1f) };
        }

        [Test]
        public void Tick_AttackerWithinRange_DealsDamage()
        {
            var damage = new EnemyContactDamage(1f);

            Assert.AreEqual(20f, damage.Tick(0.016f, Vector3.zero, One(new Vector3(1.2f, 0f, 0f))), 0.0001f);
        }

        [Test]
        public void Tick_AttackerOutOfRange_DealsNothing()
        {
            var damage = new EnemyContactDamage(1f);

            Assert.AreEqual(0f, damage.Tick(0.016f, Vector3.zero, One(new Vector3(2f, 0f, 0f))), 0.0001f);
        }

        [Test]
        public void Tick_DuringCooldown_DealsNothing()
        {
            var damage = new EnemyContactDamage(1f);
            var attackers = One(new Vector3(1f, 0f, 0f));
            damage.Tick(0.016f, Vector3.zero, attackers);

            Assert.AreEqual(0f, damage.Tick(0.5f, Vector3.zero, attackers), 0.0001f);
        }

        [Test]
        public void Tick_AfterCooldown_DealsAgain()
        {
            var damage = new EnemyContactDamage(1f);
            var attackers = One(new Vector3(1f, 0f, 0f));
            damage.Tick(0.016f, Vector3.zero, attackers);
            damage.Tick(0.6f, Vector3.zero, attackers);

            Assert.AreEqual(20f, damage.Tick(0.5f, Vector3.zero, attackers), 0.0001f);
        }

        [TestCase(0.13f, true)]  // 발치에 선 플레이어
        [TestCase(2.4f, true)]   // 기준점보다 0.9m 위
        [TestCase(2.6f, false)]  // 높은 곳으로 피함
        [TestCase(-1.2f, false)] // 아래층
        public void Tick_TallAttacker_MeasuresFromWholeBody(float playerY, bool bites)
        {
            // 브루투스: 기준점이 1.5m 높이라 기준점끼리만 재면 바닥의 플레이어를 물지 못한다.
            var damage = new EnemyContactDamage(1f);
            var attackers = new List<EnemyAttacker> { new EnemyAttacker(new Vector3(0.5f, 1.5f, 0f), 1.5f, 20f, 1f, 1.5f) };

            Assert.AreEqual(bites ? 20f : 0f, damage.Tick(0.016f, new Vector3(0f, playerY, 0f), attackers), 0.0001f);
        }

        [Test]
        public void Tick_PlayerHighAbove_DealsNothing()
        {
            // 상자 위로 피한 플레이어(1.2m 위)는 물리지 않는다.
            var damage = new EnemyContactDamage(1f);

            Assert.AreEqual(0f, damage.Tick(0.016f, new Vector3(0f, 1.2f, 0f), One(new Vector3(0.5f, 0f, 0f))), 0.0001f);
        }

        [TestCase(1f, 0f, true)]     // 거리 안, 같은 바닥
        [TestCase(1.6f, 0f, false)]  // 거리 밖
        [TestCase(0.5f, 1.2f, false)] // 상자 위로 피함: 물기 동작도 내지 않아야 한다
        [TestCase(0.5f, 0.9f, true)] // 낮은 턱
        public void IsWithinReach_MatchesDamage(float distance, float playerY, bool expected)
        {
            EnemyAttacker attacker = new EnemyAttacker(new Vector3(distance, 0f, 0f), 1.5f, 20f, 1f);

            Assert.AreEqual(expected, EnemyContactDamage.IsWithinReach(
                attacker, new Vector3(0f, playerY, 0f), EnemyContactDamage.DefaultVerticalTolerance, out _));
        }

        [Test]
        public void IsWithinReach_TallAttacker_ReachesPlayerAtItsFeet()
        {
            EnemyAttacker brutus = new EnemyAttacker(new Vector3(0.5f, 1.5f, 0f), 1.5f, 20f, 1f, 1.5f);

            Assert.IsTrue(EnemyContactDamage.IsWithinReach(
                brutus, Vector3.zero, EnemyContactDamage.DefaultVerticalTolerance, out _));
        }

        [Test]
        public void Tick_TwoAttackersAtOnce_DealsOneHit()
        {
            var damage = new EnemyContactDamage(1f);
            var attackers = new List<EnemyAttacker>
            {
                new EnemyAttacker(new Vector3(1f, 0f, 0f), 1.5f, 20f, 1f),
                new EnemyAttacker(new Vector3(-1f, 0f, 0f), 1.5f, 20f, 1f)
            };

            Assert.AreEqual(20f, damage.Tick(0.016f, Vector3.zero, attackers), 0.0001f);
        }

        [Test]
        public void LastAttackerIndex_BeforeAnyBite_IsMinusOne()
        {
            Assert.AreEqual(-1, new EnemyContactDamage(1f).LastAttackerIndex);
        }

        [Test]
        public void LastAttackerIndex_IsTheNearestAttackerThatBit()
        {
            var damage = new EnemyContactDamage(1f);
            var attackers = new List<EnemyAttacker>
            {
                new EnemyAttacker(new Vector3(1.4f, 0f, 0f), 1.5f, 20f, 1f),
                new EnemyAttacker(new Vector3(0.5f, 0f, 0f), 1.5f, 20f, 1f)
            };

            damage.Tick(0.016f, Vector3.zero, attackers);

            Assert.AreEqual(1, damage.LastAttackerIndex);
        }
    }
}
