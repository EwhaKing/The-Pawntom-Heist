using UnityEngine;

namespace Pawntom.EnemyBridge
{
    /// <summary>
    /// 개의 꼬리·귀 뼈를 움직임에 맞춰 살짝 흔든다. 연출 전용이다.
    /// <para>
    /// 사람형(Humanoid) 클립에는 꼬리와 귀가 없어서 그대로 두면 막대처럼 굳어 보인다.
    /// 모든 피어가 자기 화면에서 이동 속도만 보고 계산하므로 네트워크 상태를 쓰지 않는다.
    /// </para>
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Pawntom/Enemy/Enemy Tail Sway")]
    public sealed class EnemyTailSway : MonoBehaviour
    {
        [Tooltip("뿌리에서 끝 순서의 꼬리 뼈")]
        [SerializeField] private Transform[] _tail = new Transform[0];

        [Tooltip("귀 뼈. 꼬리보다 훨씬 작게 까딱인다")]
        [SerializeField] private Transform[] _ears = new Transform[0];

        [Tooltip("가만히 있을 때 꼬리 뼈 하나가 좌우로 흔들리는 각도")]
        [SerializeField, Range(0f, 30f)] private float _idleAngle = 5f;

        [Tooltip("달릴 때 꼬리 뼈 하나가 좌우로 흔들리는 각도")]
        [SerializeField, Range(0f, 30f)] private float _runAngle = 11f;

        [Tooltip("이 속도(m/s)에서 달릴 때 각도가 된다")]
        [SerializeField, Min(0.1f)] private float _runSpeed = 4f;

        [Tooltip("달릴 때 꼬리가 들리는 각도(뼈 하나당)")]
        [SerializeField, Range(0f, 20f)] private float _runLift = 6f;

        // 뼈마다 늦게 따라와 물결처럼 보이게 하는 위상 차(라디안).
        private const float PhaseStep = 0.7f;
        private const float SpeedSmoothing = 6f;

        private Quaternion[] _tailRest;
        private Quaternion[] _earRest;
        private Vector3 _lastPosition;
        private float _speed;
        private float _phase;

        private void Awake()
        {
            _tailRest = CaptureRest(_tail);
            _earRest = CaptureRest(_ears);
        }

        private void OnEnable()
        {
            _lastPosition = transform.position;
            _speed = 0f;
            _phase = Random.value * Mathf.PI * 2f; // 여러 마리가 같은 박자로 흔들지 않게
        }

        private static Quaternion[] CaptureRest(Transform[] bones)
        {
            Quaternion[] rest = new Quaternion[bones.Length];

            for (int i = 0; i < bones.Length; i++)
            {
                rest[i] = bones[i] != null ? bones[i].localRotation : Quaternion.identity;
            }

            return rest;
        }

        // Animator 가 몸을 움직인 뒤에 얹는다.
        private void LateUpdate()
        {
            float deltaTime = Time.deltaTime;

            if (deltaTime <= 0f || GameWorldPause.IsPaused)
            {
                _lastPosition = transform.position;
                return;
            }

            Vector3 moved = transform.position - _lastPosition;
            _lastPosition = transform.position;
            moved.y = 0f;
            _speed = Mathf.Lerp(_speed, moved.magnitude / deltaTime, 1f - Mathf.Exp(-SpeedSmoothing * deltaTime));

            float run = Mathf.Clamp01(_speed / _runSpeed);
            _phase = Mathf.Repeat(_phase + Mathf.Lerp(2.2f, 9f, run) * deltaTime, Mathf.PI * 2f);
            float angle = Mathf.Lerp(_idleAngle, _runAngle, run);
            Vector3 up = transform.up;
            Vector3 right = transform.right;

            for (int i = 0; i < _tail.Length; i++)
            {
                Transform bone = _tail[i];

                if (bone == null)
                {
                    continue;
                }

                // 뼈 축 방향은 모델마다 다르므로 몸 기준 축으로 돌린다.
                bone.localRotation = _tailRest[i];
                bone.rotation = Quaternion.AngleAxis(Mathf.Sin(_phase - i * PhaseStep) * angle, up) *
                                Quaternion.AngleAxis(_runLift * run, right) * bone.rotation;
            }

            for (int i = 0; i < _ears.Length; i++)
            {
                Transform bone = _ears[i];

                if (bone == null)
                {
                    continue;
                }

                bone.localRotation = _earRest[i];
                bone.rotation = Quaternion.AngleAxis(-14f * run + Mathf.Sin(_phase * 2f + i) * 2f * run, right) * bone.rotation;
            }
        }
    }
}
