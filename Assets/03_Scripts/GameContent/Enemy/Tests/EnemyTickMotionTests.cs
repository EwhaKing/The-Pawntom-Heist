using NUnit.Framework;
using Pawntom.Enemy.Core;
using UnityEngine;

namespace Pawntom.Enemy.Tests
{
    /// <summary>프레임 수가 달라도 적이 같은 속도로 움직이는지. 호스트 PC 가 빠를수록 적이 느려지던 문제의 회귀 시험이다.</summary>
    public sealed class EnemyTickMotionTests
    {
        private const float Tick = 1f / 64f;

        [TestCase(30f)]
        [TestCase(60f)]
        [TestCase(120f)]
        [TestCase(240f)]
        [TestCase(1000f)]
        [Description("프레임 수와 상관없이 설정한 속도로 나아가고, 걸음이 떨리지 않는다")]
        public void Advance_KeepsSpeed_AtAnyFrameRate(float framesPerSecond)
        {
            Vector3 velocity = new Vector3(2f, 0f, 0f);
            Vector3 body = Vector3.zero;
            Vector3 simulated = Vector3.zero;
            float simulatedTime = 0f;
            float slowest = float.MaxValue;
            float fastest = 0f;
            int ticks = 64 * 10;

            for (int i = 1; i <= ticks; i++)
            {
                // 이 틱까지 그려진 프레임만큼 시뮬레이션이 나아가 있다.
                while (simulatedTime + 1f / framesPerSecond <= i * Tick + 0.00001f)
                {
                    simulatedTime += 1f / framesPerSecond;
                    simulated += velocity / framesPerSecond;
                }

                Vector3 next = EnemyTickMotion.Advance(body, simulated, velocity, Tick);
                float speed = (next - body).magnitude / Tick;
                body = next;

                if (i > 32)
                {
                    slowest = Mathf.Min(slowest, speed);
                    fastest = Mathf.Max(fastest, speed);
                }
            }

            Assert.AreEqual(2f * ticks * Tick, body.x, 0.08f, "10초 동안 나아간 거리");

            if (framesPerSecond >= 60f)
            {
                Assert.Less(fastest - slowest, 0.85f, "틱마다 빠르기가 크게 흔들리면 떨려 보인다");
            }
        }

        [Test]
        [Description("멀리 옮겨지면 미끄러지지 않고 바로 맞춘다")]
        public void Advance_SnapsAfterTeleport()
        {
            Vector3 target = new Vector3(30f, 0f, -4f);
            Assert.AreEqual(target, EnemyTickMotion.Advance(Vector3.zero, target, Vector3.zero, Tick));
        }

        [Test]
        [Description("나아가는 쪽으로 정해진 각속도만큼만 돌고, 서 있으면 돌지 않는다")]
        public void Turn_FollowsVelocity_WithinTurnSpeed()
        {
            Quaternion turned = EnemyTickMotion.Turn(Quaternion.identity, Vector3.right * 2f, 90f, 0.5f);
            Assert.AreEqual(45f, turned.eulerAngles.y, 0.01f);
            Assert.AreEqual(Quaternion.identity, EnemyTickMotion.Turn(Quaternion.identity, Vector3.right * 0.01f, 90f, 0.5f));
        }
    }
}
