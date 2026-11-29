using System.Collections.Generic;

namespace Pawntom.Settings
{
    /// <summary>해상도 크기로 본 화면 비율.</summary>
    public enum AspectKind
    {
        Other = 0,
        Wide16x9 = 1,
        Wide16x10 = 2,
    }

    /// <summary>옵션창 "화면 비율" 칸. 해상도 목록을 이 비율로 좁힌다.</summary>
    public enum AspectFilter
    {
        All = 0,
        Wide16x9 = 1,
        Wide16x10 = 2,
    }

    /// <summary>해상도 한 칸(주사율은 구분하지 않는다).</summary>
    public struct ResolutionOption
    {
        public readonly int Width;
        public readonly int Height;

        public ResolutionOption(int width, int height)
        {
            Width = width;
            Height = height;
        }

        /// <summary>"1680 × 1050 (16:10)" — 16:9·16:10 이면 비율을 붙인다.</summary>
        public override string ToString()
        {
            switch (ResolutionList.Classify(Width, Height))
            {
                case AspectKind.Wide16x9:
                    return Width + " × " + Height + " (16:9)";
                case AspectKind.Wide16x10:
                    return Width + " × " + Height + " (16:10)";
                default:
                    return Width + " × " + Height;
            }
        }
    }

    /// <summary>
    /// 모니터가 알려 준 해상도 목록을 옵션창용으로 정리한다.
    /// Screen.resolutions 는 같은 크기를 주사율마다 여러 번 돌려주므로 크기만 남기고, 작은 것부터 정렬한다.
    /// </summary>
    public static class ResolutionList
    {
        /// <summary>이보다 작은 해상도는 UI 가 깨지므로 목록에서 뺀다(기준 해상도 1800×950 의 절반 남짓).</summary>
        public const int MinWidth = 800;
        public const int MinHeight = 600;

        // 1366×768(1.779)·1360×768(1.771) 도 16:9 로 본다.
        private const float AspectTolerance = 0.02f;

        /// <summary>
        /// 모니터가 목록에 안 넣어도 옵션에 보이게 할 표준 크기. 모니터 최대 크기 안에 들어가는 것만 더한다.
        /// 16:10 모니터에서 16:9, 16:9 모니터(창 모드)에서 16:10 을 고를 수 있게 한다.
        /// </summary>
        private static readonly ResolutionOption[] StandardSizes =
        {
            new ResolutionOption(1280, 720),
            new ResolutionOption(1280, 800),
            new ResolutionOption(1440, 900),
            new ResolutionOption(1600, 900),
            new ResolutionOption(1680, 1050),
            new ResolutionOption(1920, 1080),
            new ResolutionOption(1920, 1200),
            new ResolutionOption(2560, 1440),
            new ResolutionOption(2560, 1600),
        };

        public static List<ResolutionOption> Build(IList<ResolutionOption> raw)
        {
            List<ResolutionOption> result = new List<ResolutionOption>();

            if (raw == null)
            {
                return result;
            }

            for (int i = 0; i < raw.Count; i++)
            {
                ResolutionOption option = raw[i];

                if (option.Width < MinWidth || option.Height < MinHeight || Contains(result, option))
                {
                    continue;
                }

                result.Add(option);
            }

            result.Sort(Compare);
            return result;
        }

        /// <summary>
        /// <paramref name="built"/>(Build 결과)에 표준 16:9·16:10 크기 중 목록의 최대 너비·높이 안에 드는 것을 더해 새 목록으로 돌려준다.
        /// 목록이 비면 기준이 없으므로 그대로 빈 목록.
        /// </summary>
        public static List<ResolutionOption> AddStandardSizes(IReadOnlyList<ResolutionOption> built)
        {
            List<ResolutionOption> result = new List<ResolutionOption>();

            if (built == null || built.Count == 0)
            {
                return result;
            }

            int maxWidth = 0;
            int maxHeight = 0;

            for (int i = 0; i < built.Count; i++)
            {
                result.Add(built[i]);

                if (built[i].Width > maxWidth)
                {
                    maxWidth = built[i].Width;
                }

                if (built[i].Height > maxHeight)
                {
                    maxHeight = built[i].Height;
                }
            }

            for (int i = 0; i < StandardSizes.Length; i++)
            {
                ResolutionOption option = StandardSizes[i];

                if (option.Width <= maxWidth && option.Height <= maxHeight && !Contains(result, option))
                {
                    result.Add(option);
                }
            }

            result.Sort(Compare);
            return result;
        }

        /// <summary>크기의 화면 비율. 높이가 0 이하면 Other.</summary>
        public static AspectKind Classify(int width, int height)
        {
            if (width <= 0 || height <= 0)
            {
                return AspectKind.Other;
            }

            float ratio = (float)width / height;

            if (System.Math.Abs(ratio - 16f / 9f) <= AspectTolerance)
            {
                return AspectKind.Wide16x9;
            }

            if (System.Math.Abs(ratio - 16f / 10f) <= AspectTolerance)
            {
                return AspectKind.Wide16x10;
            }

            return AspectKind.Other;
        }

        /// <summary>지금 해상도에 맞는 "화면 비율" 칸. 16:9·16:10 이 아니면 All.</summary>
        public static AspectFilter FilterFor(int width, int height)
        {
            switch (Classify(width, height))
            {
                case AspectKind.Wide16x9:
                    return AspectFilter.Wide16x9;
                case AspectKind.Wide16x10:
                    return AspectFilter.Wide16x10;
                default:
                    return AspectFilter.All;
            }
        }

        /// <summary>비율에 맞는 칸만 남긴 새 목록. All 이면 전부.</summary>
        public static List<ResolutionOption> Filter(IReadOnlyList<ResolutionOption> options, AspectFilter filter)
        {
            List<ResolutionOption> result = new List<ResolutionOption>();

            if (options == null)
            {
                return result;
            }

            for (int i = 0; i < options.Count; i++)
            {
                if (filter == AspectFilter.All || (int)Classify(options[i].Width, options[i].Height) == (int)filter)
                {
                    result.Add(options[i]);
                }
            }

            return result;
        }

        /// <summary>목록에서 (width, height) 에 가장 가까운 칸. 목록이 비면 -1.</summary>
        public static int IndexOfClosest(IReadOnlyList<ResolutionOption> options, int width, int height)
        {
            if (options == null || options.Count == 0)
            {
                return -1;
            }

            int best = 0;
            long bestDistance = long.MaxValue;

            for (int i = 0; i < options.Count; i++)
            {
                long dw = options[i].Width - width;
                long dh = options[i].Height - height;
                long distance = dw * dw + dh * dh;

                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = i;
                }
            }

            return best;
        }

        private static bool Contains(List<ResolutionOption> list, ResolutionOption option)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].Width == option.Width && list[i].Height == option.Height)
                {
                    return true;
                }
            }

            return false;
        }

        private static int Compare(ResolutionOption a, ResolutionOption b)
        {
            int byWidth = a.Width.CompareTo(b.Width);
            return byWidth != 0 ? byWidth : a.Height.CompareTo(b.Height);
        }
    }
}
