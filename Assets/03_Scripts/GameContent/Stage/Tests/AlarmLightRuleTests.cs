using NUnit.Framework;

namespace Pawntom.Stage.Tests
{
    /// <summary>맵 경보: 경보가 시작된 자리에서부터 불이 꺼지고 붉은 비상등으로 바뀌어 사이렌에 맞춰 숨 쉰다.</summary>
    public sealed class AlarmLightRuleTests
    {
        [Test]
        [Description("경보의 물결이 닿기 전에는 평소 조명 그대로다")]
        public void At_BeforeTheWaveArrives_IsUntouched()
        {
            AlarmLight far = AlarmLightRule.At(0.2f, 60f);

            Assert.AreEqual(1f, far.Normal);
            Assert.AreEqual(0f, far.Red);
        }

        [Test]
        [Description("먼 조명일수록 늦게 꺼지고, 아주 멀어도 3초 안에는 꺼진다")]
        public void WaveDelay_GrowsWithDistance_AndIsCapped()
        {
            Assert.AreEqual(0f, AlarmLightRule.WaveDelay(0f));
            Assert.Greater(AlarmLightRule.WaveDelay(40f), AlarmLightRule.WaveDelay(10f));
            Assert.Less(AlarmLightRule.WaveDelay(100000f), 3f);
            Assert.AreEqual(0f, AlarmLightRule.WaveDelay(-5f));
        }

        [Test]
        [Description("꺼진 뒤 붉은 등이 켜지기 전까지 완전히 어두운 순간이 있다")]
        public void At_AfterTheCut_IsDarkForAMoment()
        {
            AlarmLight dark = AlarmLightRule.At(0.3f, 0f);

            Assert.AreEqual(0f, dark.Normal);
            Assert.AreEqual(0f, dark.Red);
        }

        [Test]
        [Description("경보가 울리는 동안 평소 조명은 돌아오지 않고, 붉은 등은 꺼지지 않는다")]
        public void At_WhileTheAlarmRuns_StaysRed()
        {
            for (float t = 2f; t < 120f; t += 0.05f)
            {
                AlarmLight light = AlarmLightRule.At(t, 20f);
                Assert.AreEqual(0f, light.Normal);
                Assert.GreaterOrEqual(light.Red, 0.4f, "도망치는 동안 길이 안 보이면 안 된다");
                Assert.LessOrEqual(light.Red, 1f);
            }
        }

        [Test]
        [Description("경보가 잦아들면 붉은 등이 다 꺼진 뒤에 평소 조명이 켜져, 두 색이 섞이지 않는다")]
        public void Ending_RedGoesOutBeforeTheLightsReturn()
        {
            AlarmLight running = AlarmLightRule.At(20f, 10f);

            Assert.AreEqual(running.Red, AlarmLightRule.Ending(running, 0f).Red);

            for (float t = 0.05f; t < 1f; t += 0.05f)
            {
                AlarmLight light = AlarmLightRule.Ending(running, t);
                Assert.IsTrue(light.Normal < 0.001f || light.Red < 0.001f);
            }

            Assert.AreEqual(1f, AlarmLightRule.Ending(running, 1f).Normal, 0.001f);
            Assert.AreEqual(0f, AlarmLightRule.Ending(running, 1f).Red, 0.001f);
        }

        [Test]
        [Description("빛은 사이렌과 같은 박자로 밝아진다")]
        public void Pulse_RepeatsWithTheSiren()
        {
            for (float t = 20f; t < 24f; t += 0.1f)
            {
                Assert.AreEqual(AlarmLightRule.Pulse(t), AlarmLightRule.Pulse(t + AlarmLightRule.SirenSeconds), 0.001f);
            }
        }

        [Test]
        [Description("시간이 지나면 덜 흔들린다")]
        public void Pulse_CalmsDown()
        {
            Assert.Greater(Depth(1f), Depth(30f) * 1.6f);
        }

        private static float Depth(float from)
        {
            float min = 1f;
            float max = 0f;

            for (float t = from; t < from + AlarmLightRule.SirenSeconds; t += 0.02f)
            {
                float pulse = AlarmLightRule.Pulse(t);
                min = System.Math.Min(min, pulse);
                max = System.Math.Max(max, pulse);
            }

            return max - min;
        }

        [Test]
        [Description("번쩍임은 1초에 세 번보다 드물다(광과민성 발작을 부르지 않는 기준)")]
        public void Flashes_StayBelowThreePerSecond()
        {
            Assert.Less(2f / AlarmLightRule.TurnSeconds, 3f);
            Assert.Less(1f / AlarmLightRule.SirenSeconds, 3f);
        }

        [Test]
        [Description("빛줄기가 벽과 나란해지면 빛이 0 이라, 뒤쪽 빛줄기로 넘어가는 순간이 튀지 않는다")]
        public void Sweep_FadesOutAlongTheWall()
        {
            Assert.AreEqual(0f, AlarmLightRule.Sweep(0f, out float start));
            Assert.AreEqual(-90f, start, 0.001f);
            Assert.AreEqual(0f, AlarmLightRule.Sweep(179.99f, out _), 0.001f);
            Assert.AreEqual(1f, AlarmLightRule.Sweep(90f, out float middle), 0.001f);
            Assert.AreEqual(0f, middle, 0.001f);
            Assert.AreEqual(AlarmLightRule.Sweep(50f, out _), AlarmLightRule.Sweep(230f, out _), 0.001f, "뒤쪽 빛줄기도 똑같이 훑는다");
        }

        [Test]
        [Description("거울의 각도는 언제나 0~360도이고 한 바퀴마다 제자리로 온다")]
        public void BeaconAngle_Wraps()
        {
            for (float t = 0f; t < 10f; t += 0.13f)
            {
                float angle = AlarmLightRule.BeaconAngle(t, 725f);
                Assert.GreaterOrEqual(angle, 0f);
                Assert.Less(angle, 360f);
            }

            Assert.AreEqual(AlarmLightRule.BeaconAngle(1f, 30f), AlarmLightRule.BeaconAngle(1f + AlarmLightRule.TurnSeconds, 30f), 0.01f);
        }

        [Test]
        [Description("사이렌은 불이 꺼진 뒤 울리고, 처음에는 크다가 물러난다")]
        public void SirenLevel_StartsAfterTheCut_AndBacksOff()
        {
            Assert.AreEqual(0f, AlarmLightRule.SirenLevel(0.1f));
            Assert.AreEqual(1f, AlarmLightRule.SirenLevel(3f));
            Assert.Less(AlarmLightRule.SirenLevel(20f), 0.5f);
            Assert.Greater(AlarmLightRule.SirenLevel(600f), 0.1f, "경보는 끝날 때까지 들려야 한다");
        }
    }
}
