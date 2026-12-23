using System;
using UnityEngine;

namespace Pawntom.Player.Core
{
    /// <summary>벽을 짚고 오르는 1인칭 두 팔 수치. 인스펙터에서 손맛을 조정한다.</summary>
    [Serializable]
    public sealed class WallClimbArmSettings
    {
        [Tooltip("한 손이 다시 같은 자리를 짚을 때까지 몸이 오르는 거리(m). 작을수록 손이 바쁘다")]
        [Min(0.1f)] public float strideMeters = 0.6f;

        [Tooltip("한 주기에서 손이 벽을 짚고 있는 비율. 0.5 보다 커야 늘 한 손은 벽을 짚는다")]
        [Range(0.5f, 0.9f)] public float contactRatio = 0.6f;

        [Tooltip("손을 가장 높이 짚을 때 눈높이 기준 높이(m)")]
        public float topHeight = 0.15f;

        [Tooltip("가운데에서 손까지 좌우 거리(m)")]
        public float handSpread = 0.15f;

        [Tooltip("눈에서 벽을 짚은 손바닥까지 앞쪽 거리(m)")]
        public float wallDistance = 0.4f;

        [Tooltip("손을 옮길 때 벽에서 떼는 거리(m)")]
        public float liftDistance = 0.07f;

        [Tooltip("높이 짚었을 때 / 끌어내렸을 때 팔을 세운 각도(도)")]
        public float topPitch = 64f;
        public float bottomPitch = 38f;

        [Tooltip("이 속도(m/s)보다 느리면 매달려 있거나 미끄러지는 것으로 보고 손을 옮기지 않는다")]
        public float minClimbSpeed = 0.4f;

        [Tooltip("벽을 짚는 자세로 바뀌는 빠르기(1/초)")]
        public float blendSpeed = 12f;
    }

    /// <summary>한 손의 자세. 벽을 마주 본 틀(x = 오른쪽, y = 위, z = 벽 쪽) 기준이고 원점은 눈이다.</summary>
    public struct ClimbHandPose
    {
        public Vector3 Palm;

        /// <summary>팔을 세운 각도(도). 0 = 벽 쪽으로 수평, 90 = 위로.</summary>
        public float Pitch;

        public bool Touching;
    }

    /// <summary>
    /// 두 손으로 번갈아 벽을 짚고 오르는 동작(엔진 오브젝트 비의존).
    /// 시간이 아니라 오른 거리로 진행한다. 짚고 있는 손은 몸이 오른 만큼 화면에서 내려가므로 벽에 붙어 있는 것으로 보이고,
    /// 내려갈 때는 같은 동작이 거꾸로 돈다.
    /// </summary>
    public sealed class WallClimbArmMotion
    {
        // 멈췄을 때 떠 있던 손을 마저 짚는 빠르기(주기/초).
        private const float SettleCyclesPerSecond = 1.6f;

        private readonly WallClimbArmSettings _s;
        private float _phase;

        public WallClimbArmMotion(WallClimbArmSettings settings)
        {
            _s = settings ?? new WallClimbArmSettings();
        }

        /// <summary>벽을 짚는 자세의 비중 0~1.</summary>
        public float Weight { get; private set; }

        /// <param name="climbing">벽에 매달려 있다.</param>
        /// <param name="climbSpeed">벽을 따라 움직이는 속도(m/s). 내려가면 음수.</param>
        public void Tick(float dt, bool climbing, float climbSpeed)
        {
            if (dt <= 0f)
            {
                return;
            }

            if (climbing && Weight < 0.01f)
            {
                _phase = 0f; // 새로 붙을 때는 두 손 다 벽에 댄 자세에서 시작한다.
            }

            Weight = Mathf.Lerp(Weight, climbing ? 1f : 0f, 1f - Mathf.Exp(-_s.blendSpeed * dt));

            if (!climbing && Weight < 0.01f)
            {
                Weight = 0f;
                return;
            }

            if (Mathf.Abs(climbSpeed) >= _s.minClimbSpeed)
            {
                _phase = Mathf.Repeat(_phase + climbSpeed * dt / _s.strideMeters, 1f);
            }
            else if (!IsTouching(_phase) || !IsTouching(OtherHand(_phase)))
            {
                _phase = Mathf.Repeat(_phase + dt * SettleCyclesPerSecond, 1f);
            }
        }

        public ClimbHandPose GetHand(bool right)
        {
            float phase = right ? _phase : OtherHand(_phase);
            float contact = _s.contactRatio;
            bool touching = IsTouching(phase);
            float travel = _s.strideMeters * contact;
            float down; // 0 = 가장 높이, 1 = 가장 낮게
            float lift = 0f;

            if (touching)
            {
                down = phase / contact;
            }
            else
            {
                float u = (phase - contact) / (1f - contact);
                down = 1f - u * u * (3f - 2f * u);
                lift = Mathf.Sin(u * Mathf.PI) * _s.liftDistance;
            }

            return new ClimbHandPose
            {
                Palm = new Vector3(right ? _s.handSpread : -_s.handSpread, _s.topHeight - down * travel, _s.wallDistance - lift),
                Pitch = Mathf.Lerp(_s.topPitch, _s.bottomPitch, down),
                Touching = touching
            };
        }

        private bool IsTouching(float phase)
        {
            return phase < _s.contactRatio;
        }

        private static float OtherHand(float phase)
        {
            return Mathf.Repeat(phase + 0.5f, 1f);
        }
    }
}
