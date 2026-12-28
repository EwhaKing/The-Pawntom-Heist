using System.Collections.Generic;
using Pawntom.Enemy.Core;
using UnityEngine;

namespace Pawntom.Enemy.Adapters
{
    /// <summary>지금 씬에 있는 문 전체. 문이 스폰될 때 스스로 오르고 사라질 때 내려간다.</summary>
    public static class EnemyDoorways
    {
        private static readonly List<IEnemyDoorway> Doors = new List<IEnemyDoorway>(40);

        public static IReadOnlyList<IEnemyDoorway> All
        {
            get { return Doors; }
        }

        public static void Register(IEnemyDoorway door)
        {
            if (door != null && !Doors.Contains(door))
            {
                Doors.Add(door);
            }
        }

        public static void Unregister(IEnemyDoorway door)
        {
            Doors.Remove(door);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Doors.Clear();
        }
    }
}
