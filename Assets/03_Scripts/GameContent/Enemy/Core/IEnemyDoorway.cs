using UnityEngine;

namespace Pawntom.Enemy.Core
{
    /// <summary>
    /// 적이 지나가려면 먼저 열거나 부숴야 하는 문.
    /// <para>문이 어떻게 생겼고 어떻게 동기화되는지는 모른다 — 게임 쪽 격벽이 이 모양으로 자신을 내놓는다(DIP).</para>
    /// </summary>
    public interface IEnemyDoorway
    {
        /// <summary>지금 지나갈 수 있는가(열려 있거나 부서졌다).</summary>
        bool IsPassable { get; }

        /// <summary>문 자리의 가운데. 높이는 쓰지 않는다.</summary>
        Vector3 Center { get; }

        /// <summary>문을 지나는 수평 방향(길이 1). 앞뒤는 가리지 않는다.</summary>
        Vector3 Through { get; }

        /// <summary>문 폭의 절반(m).</summary>
        float HalfWidth { get; }

        /// <summary>열고 지나간다. 잠긴 문도 열며, 지나간 뒤 스스로 닫혀 원래 상태로 돌아간다. 상태 권한에서만 부른다.</summary>
        void OpenForEnemy();

        /// <summary>한 번 들이받는다. 몇 번을 버티는지는 문이 정한다. 상태 권한에서만 부른다.</summary>
        void TakeBreachHit();
    }

    /// <summary>길이 닫힌 문을 지나는 자리.</summary>
    public struct EnemyDoorCrossing
    {
        public IEnemyDoorway Door;

        /// <summary>문 면 위에서 길이 지나는 점.</summary>
        public Vector3 Point;

        /// <summary>지나가는 방향(수평, 길이 1).</summary>
        public Vector3 Direction;
    }

    /// <summary>문을 없는 셈 치고 길을 찾는 쪽.</summary>
    public interface IEnemyDoorRouter
    {
        /// <summary>from 에서 to 로 가는 가장 짧은 길에서 처음 만나는 닫힌 문. 길이 없거나 막는 문이 없으면 false.</summary>
        bool TryFindFirstClosed(Vector3 from, Vector3 to, out EnemyDoorCrossing crossing);

        /// <summary>문을 열거나 부수면 닿을 수 있는 자리인가. 규칙은 <see cref="IEnemyMotor.CanReach"/> 와 같다.</summary>
        bool CanReach(Vector3 from, Vector3 target, out Vector3 nearest);
    }
}
