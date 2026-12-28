using System.Collections.Generic;
using NUnit.Framework;
using Pawntom.Enemy.Core;

namespace Pawntom.Enemy.Tests
{
    public sealed class EnemyAvoidancePriorityTests
    {
        [Test]
        public void Pick_ThirtyNineAgents_AllDifferent()
        {
            List<int> used = Fill(39);

            CollectionAssert.AllItemsAreUnique(used);
        }

        [TestCase(1)]
        [TestCase(39)]
        [TestCase(60)]
        public void Pick_AnyCount_StaysInRange(int count)
        {
            List<int> used = Fill(count);

            Assert.That(used, Is.All.InRange(EnemyAvoidancePriority.Min, EnemyAvoidancePriority.Max));
        }

        [Test]
        public void Pick_AfterOneLeavesAndReturns_DoesNotCollideWithRemaining()
        {
            // 4마리 중 두 번째가 꺼졌다 다시 켜진다. 번호(순서)로 정하면 남은 적과 겹쳤다.
            List<int> used = Fill(4);
            used.RemoveAt(1);

            Assert.IsFalse(used.Contains(EnemyAvoidancePriority.Pick(used)));
        }

        [Test]
        public void Pick_NullList_ReturnsMin()
        {
            Assert.AreEqual(EnemyAvoidancePriority.Min, EnemyAvoidancePriority.Pick(null));
        }

        private static List<int> Fill(int count)
        {
            List<int> used = new List<int>(count);

            for (int i = 0; i < count; i++)
            {
                used.Add(EnemyAvoidancePriority.Pick(used));
            }

            return used;
        }
    }
}
