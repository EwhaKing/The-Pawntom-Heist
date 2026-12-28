using System;
using UnityEngine;

namespace Pawntom.Enemy.Core
{
    /// <summary>
    /// 문을 다룰 줄 아는 적(브루투스)의 이동. 기획 §3.3 "문을 우회하지 않고 문을 포함한 최단 경로".
    /// <para>
    /// 실제 걸음은 안에 든 이동 담당이 그대로 한다. 이 클래스는 목적지로 가는 길에 닫힌 문이 있으면 그 문까지만 보내고,
    /// 쫓는 중이 아니면 열고 지나가고 쫓는 중이면 들이받아 부순 뒤 원래 목적지로 이어 보낸다.
    /// 두뇌는 문이 있는 줄도 모른다. 부수느라 서 있는 동안만 <see cref="IsBusyAtDoor"/> 로 알린다.
    /// </para>
    /// </summary>
    public sealed class DoorwayEnemyMotor : IEnemyMotor
    {
        // 목적지가 이만큼 옮겨지거나 이 시간이 지나면 길을 다시 찾는다. 문은 언제든 남이 여닫는다.
        private const float RerouteDistance = 0.75f;
        private const float RerouteSeconds = 0.15f;

        // 부수는 중에 이 문이 아직 길을 막는지 다시 보는 간격. 대상이 다른 문으로 돌아 나왔을 수 있다.
        private const float BreachRecheckSeconds = 0.5f;

        // 서는 자리에 이만큼 가까워지면 도착한 것으로 본다.
        private const float StandTolerance = 0.25f;

        // 문틀에서 이만큼 안쪽에 선다(몸 반지름).
        private const float BodyMargin = 0.9f;

        private readonly IEnemyMotor _inner;
        private readonly IEnemyDoorRouter _router;
        private readonly EnemyDoorSettings _settings;
        private readonly Func<bool> _mayBreach;

        private Vector3 _goal;
        private float _speed;
        private bool _hasGoal;
        private Vector3 _routedGoal;
        private float _routeAge;
        private EnemyDoorCrossing _crossing;
        private bool _hasCrossing;

        private bool _breaching;
        private float _breachSeconds;
        private float _nextImpact;
        private float _recheckTimer;

        /// <param name="mayBreach">지금 문을 부숴도 되는가(쫓는 중). 아니면 열고 지나간다.</param>
        public DoorwayEnemyMotor(IEnemyMotor inner, IEnemyDoorRouter router, EnemyDoorSettings settings, Func<bool> mayBreach)
        {
            _inner = inner ?? throw new ArgumentNullException("inner");
            _router = router ?? throw new ArgumentNullException("router");
            _settings = settings ?? throw new ArgumentNullException("settings");
            _mayBreach = mayBreach ?? throw new ArgumentNullException("mayBreach");
        }

        public bool IsBusyAtDoor
        {
            get { return _breaching; }
        }

        /// <summary>부수고 있는 문. 아니면 null.</summary>
        public IEnemyDoorway BreachingDoor
        {
            get { return _breaching ? _crossing.Door : null; }
        }

        public Vector3 Position
        {
            get { return _inner.Position; }
        }

        public Vector3 Forward
        {
            get { return _inner.Forward; }
        }

        public bool HasArrived
        {
            get { return !_hasCrossing && !_breaching && _inner.HasArrived; }
        }

        public void MoveTo(Vector3 destination, float speed)
        {
            _goal = destination;
            _speed = speed;
            _hasGoal = true;

            if (_breaching)
            {
                return; // 부수는 중에는 목적지만 새로 알아 둔다
            }

            if (_routeAge >= RerouteSeconds || HorizontalDistance(_goal, _routedGoal) > RerouteDistance)
            {
                Reroute();
            }
            else
            {
                Send();
            }
        }

        /// <summary>두뇌보다 먼저 한 틱 흘려보낸다. 문이 열렸는지 보고, 문 앞에서 할 일을 한다.</summary>
        public void Tick(float deltaTime)
        {
            _routeAge += deltaTime;

            if (!_hasGoal)
            {
                return;
            }

            if (_breaching)
            {
                TickBreach(deltaTime);
                return;
            }

            if (_routeAge >= RerouteSeconds || (_hasCrossing && _crossing.Door.IsPassable))
            {
                Reroute();
            }

            if (!_hasCrossing)
            {
                return;
            }

            float distance = HorizontalDistance(_inner.Position, _crossing.Point);

            if (!_mayBreach())
            {
                // 다 와서 멈춰 서지 않게 걸어오는 동안 미리 연다.
                if (distance <= _settings.OpenDistance)
                {
                    _crossing.Door.OpenForEnemy();
                }

                return;
            }

            if (HorizontalDistance(_inner.Position, StandPoint()) <= StandTolerance || distance <= _settings.StandDistance)
            {
                BeginBreach();
            }
        }

        public void Stop()
        {
            Forget();
            _inner.Stop();
        }

        public void SlowToStop()
        {
            Forget();
            _inner.SlowToStop();
        }

        public bool CanReach(Vector3 target, out Vector3 nearest)
        {
            return _router.CanReach(_inner.Position, target, out nearest);
        }

        public Vector3 LimitToWalkable(Vector3 from, Vector3 to)
        {
            return _inner.LimitToWalkable(from, to);
        }

        public void SetMotionProfile(float acceleration, float turnSpeedDegrees, bool brakeNearDestination)
        {
            _inner.SetMotionProfile(acceleration, turnSpeedDegrees, brakeNearDestination);
        }

        public void Face(Vector3 target, float degreesPerSecond, float deltaTime)
        {
            if (!_breaching)
            {
                _inner.Face(target, degreesPerSecond, deltaTime);
            }
        }

        private void Reroute()
        {
            _routeAge = 0f;
            _routedGoal = _goal;
            _hasCrossing = _router.TryFindFirstClosed(_inner.Position, _goal, out _crossing);
            Send();
        }

        private void Send()
        {
            _inner.MoveTo(_hasCrossing ? StandPoint() : _goal, _speed);
        }

        private Vector3 StandPoint()
        {
            return EnemyDoorRoute.StandPoint(_crossing, _settings.StandDistance, BodyMargin);
        }

        private void BeginBreach()
        {
            _breaching = true;
            _breachSeconds = 0f;
            _nextImpact = _settings.FirstImpactSeconds;
            _recheckTimer = 0f;
            _inner.Stop();
        }

        private void TickBreach(float deltaTime)
        {
            _recheckTimer += deltaTime;

            if (!_mayBreach() || _crossing.Door.IsPassable || IsNoLongerInTheWay())
            {
                EndBreach();
                return;
            }

            _inner.Face(_crossing.Point, _settings.TurnSpeedDegrees, deltaTime);
            _breachSeconds += deltaTime;

            if (_breachSeconds < _nextImpact)
            {
                return;
            }

            _nextImpact += _settings.ImpactIntervalSeconds;
            _crossing.Door.TakeBreachHit();

            if (_crossing.Door.IsPassable)
            {
                EndBreach();
            }
        }

        private bool IsNoLongerInTheWay()
        {
            if (_recheckTimer < BreachRecheckSeconds)
            {
                return false;
            }

            _recheckTimer = 0f;
            EnemyDoorCrossing now;
            return !_router.TryFindFirstClosed(_inner.Position, _goal, out now) || now.Door != _crossing.Door;
        }

        private void EndBreach()
        {
            _breaching = false;
            Reroute();
        }

        private void Forget()
        {
            _hasGoal = false;
            _hasCrossing = false;
            _breaching = false;
        }

        private static float HorizontalDistance(Vector3 a, Vector3 b)
        {
            a.y = b.y = 0f;
            return Vector3.Distance(a, b);
        }
    }
}
