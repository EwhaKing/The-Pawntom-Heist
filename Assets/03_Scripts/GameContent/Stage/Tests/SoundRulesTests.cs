using System.Collections.Generic;
using NUnit.Framework;

namespace Pawntom.Stage.Tests
{
    public class SoundRulesTests
    {
        private static readonly Stride Cat = new Stride(1.3f, 0.55f, 3.2f, 0.95f);

        private static int CountSteps(float speed, float seconds, int fps, bool grounded = true)
        {
            StepCounter counter = new StepCounter();
            int steps = 0;
            float dt = 1f / fps;

            for (int i = 0; i < seconds * fps; i++)
            {
                if (counter.Advance(speed * dt, dt, grounded, Cat))
                {
                    steps++;
                }
            }

            return steps;
        }

        [TestCase(30)]
        [TestCase(60)]
        [TestCase(120)]
        public void Steps_WalkTenSeconds_SameCountAtEveryFrameRate(int fps)
        {
            // 13m ÷ 0.55m ≈ 23.6걸음
            Assert.That(CountSteps(1.3f, 10f, fps), Is.InRange(23, 25));
        }

        [Test]
        public void Steps_Run_FasterThanWalk()
        {
            Assert.That(CountSteps(3.2f, 10f, 60), Is.GreaterThan(CountSteps(1.3f, 10f, 60)));
        }

        [Test]
        public void Steps_InTheAirOrStandingStill_Silent()
        {
            Assert.That(CountSteps(3.2f, 5f, 60, grounded: false), Is.Zero);
            Assert.That(CountSteps(0.1f, 5f, 60), Is.Zero);
        }

        [Test]
        public void Steps_LongFrame_OneSoundOnly()
        {
            StepCounter counter = new StepCounter();
            Assert.That(counter.Advance(3f, 1f, true, Cat), Is.True);
            Assert.That(counter.Advance(0.01f, 0.01f, true, Cat), Is.False);
        }

        [Test]
        public void Phase_LoopingClip_EachFootOncePerCycle()
        {
            int left = 0;
            int right = 0;
            float before = 0f;

            for (float after = 0.013f; after < 5f; after += 0.013f)
            {
                left += CyclePhase.Crossed(before, after, 0.34f) ? 1 : 0;
                right += CyclePhase.Crossed(before, after, 0.83f) ? 1 : 0;
                before = after;
            }

            Assert.That(left, Is.EqualTo(5));
            Assert.That(right, Is.EqualTo(5));
            Assert.That(CyclePhase.Crossed(3.9f, 0.1f, 0.34f), Is.False, "동작이 처음부터 다시 시작한 것은 걸음이 아니다");
        }

        [Test]
        public void Shuffle_ManyPicks_NeverRepeatsAndUsesAll()
        {
            SoundShuffle shuffle = new SoundShuffle();
            System.Random random = new System.Random(3);
            HashSet<int> used = new HashSet<int>();
            int last = -1;

            for (int i = 0; i < 400; i++)
            {
                int pick = shuffle.Next(4, (float)random.NextDouble());
                Assert.That(pick, Is.InRange(0, 3));
                Assert.That(pick, Is.Not.EqualTo(last));
                used.Add(pick);
                last = pick;
            }

            Assert.That(used.Count, Is.EqualTo(4));
        }

        [Test]
        public void Shuffle_NoneOrOne_Safe()
        {
            SoundShuffle shuffle = new SoundShuffle();
            Assert.That(shuffle.Next(0, 0.5f), Is.EqualTo(-1));
            Assert.That(shuffle.Next(1, 0.99f), Is.Zero);
            Assert.That(shuffle.Next(1, 0f), Is.Zero);
        }

        [Test]
        public void Gain_FurtherAway_FallsSmoothlyToZero()
        {
            Assert.That(SoundSpace.Gain(1f, 2f, 20f), Is.EqualTo(1f));
            Assert.That(SoundSpace.Gain(2f, 2f, 20f), Is.EqualTo(1f));
            float last = 1f;

            for (float d = 2.5f; d < 20f; d += 0.5f)
            {
                float gain = SoundSpace.Gain(d, 2f, 20f);
                Assert.That(gain, Is.LessThan(last));
                last = gain;
            }

            Assert.That(last, Is.LessThan(0.01f));
            Assert.That(SoundSpace.Gain(20f, 2f, 20f), Is.Zero);
        }

        [Test]
        public void Walls_MoreWalls_QuieterAndDuller()
        {
            for (int walls = 0; walls < 3; walls++)
            {
                Assert.That(SoundSpace.WallGain(walls + 1), Is.LessThan(SoundSpace.WallGain(walls)));
                Assert.That(SoundSpace.WallCutoff(walls + 1), Is.LessThan(SoundSpace.WallCutoff(walls)));
            }

            Assert.That(SoundSpace.WallGain(9), Is.GreaterThan(0f));
        }

        [Test]
        public void Echo_BiggerRoom_LongerAndStronger()
        {
            RoomEcho closet = RoomEcho.FromMeanDistance(1.2f);
            RoomEcho hall = RoomEcho.FromMeanDistance(12f);
            Assert.That(hall.DecaySeconds, Is.GreaterThan(closet.DecaySeconds * 2f));
            Assert.That(hall.LevelDecibels, Is.GreaterThan(closet.LevelDecibels));
            Assert.That(hall.FirstReflectionSeconds, Is.GreaterThan(closet.FirstReflectionSeconds));
        }
    }
}
