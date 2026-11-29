using System.Collections.Generic;
using NUnit.Framework;
using Pawntom.Settings;

namespace Pawntom.Settings.Tests
{
    public sealed class ResolutionListTests
    {
        private static List<ResolutionOption> Raw()
        {
            // Screen.resolutions 는 주사율마다 같은 크기를 반복해서 준다.
            return new List<ResolutionOption>
            {
                new ResolutionOption(1920, 1080),
                new ResolutionOption(1280, 720),
                new ResolutionOption(1920, 1080),
                new ResolutionOption(640, 480),
                new ResolutionOption(2560, 1440),
                new ResolutionOption(1280, 720),
            };
        }

        [Test]
        public void Build_RemovesDuplicateSizes()
        {
            Assert.AreEqual(3, ResolutionList.Build(Raw()).Count);
        }

        [Test]
        public void Build_DropsTooSmallSizes()
        {
            List<ResolutionOption> built = ResolutionList.Build(Raw());
            Assert.IsFalse(built.Exists(r => r.Width == 640));
        }

        [Test]
        public void Build_SortsAscending()
        {
            List<ResolutionOption> built = ResolutionList.Build(Raw());
            Assert.AreEqual(1280, built[0].Width);
        }

        [Test]
        public void Build_Null_ReturnsEmpty()
        {
            Assert.AreEqual(0, ResolutionList.Build(null).Count);
        }

        [TestCase(1920, 1080, 1)]
        [TestCase(1900, 1000, 1)]
        [TestCase(3840, 2160, 2)]
        [TestCase(100, 100, 0)]
        public void IndexOfClosest_PicksNearestSize(int width, int height, int expected)
        {
            List<ResolutionOption> built = ResolutionList.Build(Raw());
            Assert.AreEqual(expected, ResolutionList.IndexOfClosest(built, width, height));
        }

        [Test]
        public void IndexOfClosest_EmptyList_ReturnsMinusOne()
        {
            Assert.AreEqual(-1, ResolutionList.IndexOfClosest(new List<ResolutionOption>(), 1920, 1080));
        }

        // ── 화면 비율(16:9 / 16:10) ──

        [TestCase(1920, 1080, AspectKind.Wide16x9)]
        [TestCase(1366, 768, AspectKind.Wide16x9)]
        [TestCase(2560, 1440, AspectKind.Wide16x9)]
        [TestCase(1920, 1200, AspectKind.Wide16x10)]
        [TestCase(1680, 1050, AspectKind.Wide16x10)]
        [TestCase(1280, 800, AspectKind.Wide16x10)]
        [TestCase(1024, 768, AspectKind.Other)]
        [TestCase(1920, 0, AspectKind.Other)]
        public void Classify_ReturnsAspectOfSize(int width, int height, AspectKind expected)
        {
            Assert.AreEqual(expected, ResolutionList.Classify(width, height));
        }

        [Test]
        public void ToString_16x10Size_ShowsAspectLabel()
        {
            Assert.AreEqual("1680 × 1050 (16:10)", new ResolutionOption(1680, 1050).ToString());
        }

        [Test]
        public void ToString_OtherAspect_ShowsSizeOnly()
        {
            Assert.AreEqual("1024 × 768", new ResolutionOption(1024, 768).ToString());
        }

        private static List<ResolutionOption> Monitor1080p()
        {
            // 16:10 크기를 알려 주지 않는 1080p 모니터
            return ResolutionList.Build(new List<ResolutionOption>
            {
                new ResolutionOption(1280, 720),
                new ResolutionOption(1920, 1080),
            });
        }

        [Test]
        public void AddStandardSizes_1080pMonitor_Adds16x10SizeThatFits()
        {
            List<ResolutionOption> list = ResolutionList.AddStandardSizes(Monitor1080p());
            Assert.IsTrue(list.Exists(r => r.Width == 1680 && r.Height == 1050));
        }

        [Test]
        public void AddStandardSizes_1080pMonitor_SkipsSizeTallerThanMonitor()
        {
            List<ResolutionOption> list = ResolutionList.AddStandardSizes(Monitor1080p());
            Assert.IsFalse(list.Exists(r => r.Width == 1920 && r.Height == 1200));
        }

        [Test]
        public void AddStandardSizes_KeepsAscendingOrder()
        {
            List<ResolutionOption> list = ResolutionList.AddStandardSizes(Monitor1080p());
            bool sorted = true;

            for (int i = 1; i < list.Count; i++)
            {
                sorted &= list[i - 1].Width < list[i].Width || (list[i - 1].Width == list[i].Width && list[i - 1].Height < list[i].Height);
            }

            Assert.IsTrue(sorted);
        }

        [Test]
        public void AddStandardSizes_DoesNotDuplicateMonitorSizes()
        {
            List<ResolutionOption> list = ResolutionList.AddStandardSizes(Monitor1080p());
            Assert.AreEqual(1, list.FindAll(r => r.Width == 1920 && r.Height == 1080).Count);
        }

        [Test]
        public void AddStandardSizes_Empty_StaysEmpty()
        {
            Assert.AreEqual(0, ResolutionList.AddStandardSizes(new List<ResolutionOption>()).Count);
        }

        [Test]
        public void Filter_Wide16x10_KeepsOnly16x10()
        {
            List<ResolutionOption> list = ResolutionList.Filter(ResolutionList.AddStandardSizes(Monitor1080p()), AspectFilter.Wide16x10);
            Assert.IsTrue(list.Count > 0 && list.TrueForAll(r => ResolutionList.Classify(r.Width, r.Height) == AspectKind.Wide16x10));
        }

        [Test]
        public void Filter_All_KeepsEverything()
        {
            List<ResolutionOption> all = ResolutionList.AddStandardSizes(Monitor1080p());
            Assert.AreEqual(all.Count, ResolutionList.Filter(all, AspectFilter.All).Count);
        }

        [TestCase(1680, 1050, AspectFilter.Wide16x10)]
        [TestCase(1920, 1080, AspectFilter.Wide16x9)]
        [TestCase(1024, 768, AspectFilter.All)]
        public void FilterFor_PicksFilterMatchingSize(int width, int height, AspectFilter expected)
        {
            Assert.AreEqual(expected, ResolutionList.FilterFor(width, height));
        }
    }
}
