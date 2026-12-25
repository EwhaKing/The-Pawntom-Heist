using Pawntom.Enemy.Authoring;
using Pawntom.Enemy.Core;
using Pawntom.Stage;
using UnityEngine;

namespace Pawntom.EnemyBridge
{
    /// <summary>
    /// 적의 소리. 발이 바닥에 닿는 순간의 발소리와, 냄새 맡기·짖기·으르렁거리기·물기.
    /// <para>
    /// 모든 피어에 복제된 상태(<see cref="NetworkEnemyAgent"/>)와 애니메이션만 보고 내므로, 참가자도 호스트와 같은 소리를 듣는다.
    /// 숨어서 움직이는 게임이라 소리가 곧 정보다. 순찰 중에도 이따금 킁킁거려서 모퉁이 너머에 있는 것을 알 수 있다.
    /// </para>
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Pawntom/Enemy/Enemy Voice")]
    public sealed class EnemyVoice : MonoBehaviour
    {
        [Header("소리")]
        [SerializeField] private SfxId step = SfxId.DogStep;
        [Tooltip("침입자를 발견했다")]
        [SerializeField] private SfxId spot = SfxId.DogBark;
        [Tooltip("쫓는 동안 되풀이한다")]
        [SerializeField] private SfxId chase = SfxId.DogGrowl;
        [Tooltip("순찰하며 이따금, 그리고 발자국을 알아챘을 때")]
        [SerializeField] private SfxId sniff = SfxId.DogSniff;
        [Tooltip("동료를 부른다")]
        [SerializeField] private SfxId call = SfxId.DogHowl;
        [Tooltip("문다, 때린다")]
        [SerializeField] private SfxId attack = SfxId.DogBite;
        [Tooltip("기절했다")]
        [SerializeField] private SfxId hurt = SfxId.DogWhimper;

        [Header("발이 닿는 때")]
        [Tooltip("걷기·달리기 한 주기에서 왼발과 오른발이 바닥에 닿는 지점(0~1). 두 동작이 같다(실측)")]
        [SerializeField, Range(0f, 1f)] private float leftFoot = 0.34f;
        [SerializeField, Range(0f, 1f)] private float rightFoot = 0.83f;
        [Tooltip("카펫 위에서의 발소리 크기")]
        [SerializeField, Range(0f, 1f)] private float carpetStep = 0.45f;

        [Header("간격(초)")]
        [SerializeField] private Vector2 patrolEvery = new Vector2(9f, 18f);
        [SerializeField] private Vector2 chaseEvery = new Vector2(2.2f, 4f);

        private static readonly int MoveState = Animator.StringToHash("Move");
        private static readonly int AttackState = Animator.StringToHash("Attack");

        private NetworkEnemyAgent _network;
        private Animator _animator;
        private AmbienceSfx _ground;
        private EnemyState _state;
        private int _spotCount;
        private int _noticeCount;
        private bool _stunned;
        private bool _attacking;
        private bool _known;
        private float _cycle;
        private bool _moving;
        private float _nextMutter;
        private Vector3 _lastPosition;

        private Vector3 Mouth => transform.position + Vector3.up * 0.3f;

        private void Awake()
        {
            _network = GetComponent<NetworkEnemyAgent>();
            _animator = GetComponentInChildren<Animator>(true);
        }

        private void OnEnable()
        {
            DoorBreakView.Struck += HandleDoorStruck;
            DoorBreakView.Shattered += HandleDoorShattered;
            _known = false;
            _lastPosition = transform.position;
        }

        private void OnDisable()
        {
            DoorBreakView.Struck -= HandleDoorStruck;
            DoorBreakView.Shattered -= HandleDoorShattered;
        }

        private void LateUpdate()
        {
            Vector3 position = transform.position;
            float moved = (position - _lastPosition).magnitude;
            _lastPosition = position;
            WatchFeet(moved, position);

            if (_network == null || _network.Object == null || !_network.Object.IsValid)
            {
                return;
            }

            WatchState();
        }

        private void WatchFeet(float moved, Vector3 position)
        {
            if (_animator == null || !_animator.isActiveAndEnabled)
            {
                return;
            }

            AnimatorStateInfo state = _animator.GetCurrentAnimatorStateInfo(0);
            bool moving = state.shortNameHash == MoveState && moved > 0.0005f && moved < 1.5f;
            float cycle = state.normalizedTime;

            if (moving && _moving &&
                (CyclePhase.Crossed(_cycle, cycle, leftFoot) || CyclePhase.Crossed(_cycle, cycle, rightFoot)))
            {
                float level = _state == EnemyState.Chase ? 1f : 0.75f;
                Vector3 floor = position;

                if (OnCarpet(position))
                {
                    level *= carpetStep;
                }

                floor.y -= 0.9f;
                GameSfx.PlayAt(step, floor, level);
            }

            _moving = moving;
            _cycle = cycle;

            bool attacking = state.shortNameHash == AttackState;

            if (attacking && !_attacking)
            {
                GameSfx.PlayAt(attack, Mouth);
            }

            _attacking = attacking;
        }

        private bool OnCarpet(Vector3 position)
        {
            if (_ground == null && GameSfx.Instance != null)
            {
                _ground = GameSfx.Instance.GetComponent<AmbienceSfx>();
            }

            return _ground != null && _ground.SurfaceAt(position) == FloorSurface.Carpet;
        }

        private void WatchState()
        {
            EnemyState state = _network.State;
            int spots = _network.SpotNoticeCount;
            int notices = _network.TraceNoticeCount;
            bool stunned = _network.IsStunned;

            if (!_known)
            {
                // 늦게 들어온 참가자에게 지나간 일을 다시 들려주지 않는다.
                _known = true;
                _nextMutter = Time.time + Random.Range(patrolEvery.x, patrolEvery.y) * Random.value;
            }
            else
            {
                if (stunned && !_stunned)
                {
                    Say(hurt, 0.8f);
                }
                else if (state == EnemyState.Alert && _state != EnemyState.Alert)
                {
                    Say(call, 3f);
                }
                else if (spots > _spotCount || (state == EnemyState.Chase && _state != EnemyState.Chase))
                {
                    Say(spot, 1.4f);
                }
                else if (notices > _noticeCount)
                {
                    Say(sniff, 1.2f);
                }
                else if (Time.time >= _nextMutter && !stunned)
                {
                    Say(state == EnemyState.Chase ? chase : sniff, 0f);
                }
            }

            if (state != _state)
            {
                _nextMutter = Mathf.Min(_nextMutter, Time.time + NextGap(state));
            }

            _state = state;
            _spotCount = spots;
            _noticeCount = notices;
            _stunned = stunned;
        }

        /// <param name="quietFor">이 소리가 끝날 때까지 다른 소리를 미루는 시간(초).</param>
        private void Say(SfxId id, float quietFor)
        {
            GameSfx.PlayAt(id, Mouth);
            _nextMutter = Time.time + quietFor + NextGap(_network.State);
        }

        private float NextGap(EnemyState state)
        {
            Vector2 gap = state == EnemyState.Chase ? chaseEvery : patrolEvery;
            return Random.Range(gap.x, gap.y);
        }

        // 문을 들이받을 때마다 힘쓰는 소리를 내고, 뚫고 나오며 포효한다. 문 바로 앞에 있는 적만 낸다.
        private void HandleDoorStruck(DoorBreakView door, int hits)
        {
            if (IsAt(door))
            {
                Say(chase, 0.8f);
            }
        }

        private void HandleDoorShattered(DoorBreakView door)
        {
            if (IsAt(door))
            {
                Say(spot, 1.4f);
            }
        }

        private bool IsAt(DoorBreakView door)
        {
            return (door.Center - transform.position).sqrMagnitude < 3f * 3f;
        }
    }
}
