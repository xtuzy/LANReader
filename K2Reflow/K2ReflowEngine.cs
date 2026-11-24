using SkiaSharp;

namespace K2Reflow;

/// <summary>
/// k2pdfopt 扫描版页面重排引擎主入口（纯位图输入/输出，支持可插拔布局检测器）。
/// </summary>
public sealed class K2ReflowEngine
{
    private readonly ILayoutDetector _layoutDetector;

    /// <summary>
    /// 使用指定布局检测器初始化引擎；默认使用零依赖的 <see cref="ProjectionLayoutDetector"/>。
    /// </summary>
    public K2ReflowEngine(ILayoutDetector? layoutDetector = null)
    {
        _layoutDetector = layoutDetector ?? new ProjectionLayoutDetector();
    }

    /// <summary>
    /// 对单张扫描页面位图执行分析与重排。
    /// </summary>
    public ReflowResult ReflowPage(SKBitmap sourcePage, ReflowOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(sourcePage);
        options ??= new ReflowOptions();

        var (prepared, skewDeg) = PreparePage(sourcePage, options);
        bool ownsPrepared = !ReferenceEquals(prepared, sourcePage);

        try
        {
            var regions = _layoutDetector.Detect(prepared, options);
            var allTokens = regions.SelectMany(r => r.Rows).SelectMany(row => row.Words).ToList();
            var streams = new List<PageReflower.SourceTokenStream>
            {
                new(0, allTokens)
            };

            var layouts = PageReflower.Reflow(streams, options);
            var outPages = PageRenderer.RenderPages([prepared], layouts, options);
            var marked = options.GenerateMarkedSource
                ? PageRenderer.RenderMarkedSource(prepared, regions)
                : null;

            return new ReflowResult(
                outPages,
                marked,
                skewDeg,
                regions.Count,
                regions.Sum(r => r.Rows.Count),
                allTokens.Count);
        }
        finally
        {
            if (ownsPrepared)
            {
                prepared.Dispose();
            }
        }
    }

    /// <summary>
    /// 批量重排多张扫描页面（支持跨源页面连续流式排版，或通过 BreakAfterSourcePage 强制分页）。
    /// </summary>
    public List<SKBitmap> ReflowPages(IEnumerable<SKBitmap> sourcePages, ReflowOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(sourcePages);
        options ??= new ReflowOptions();

        var preparedPages = new List<SKBitmap>();
        var ownsFlags = new List<bool>();
        var streams = new List<PageReflower.SourceTokenStream>();

        try
        {
            int idx = 0;
            foreach (var src in sourcePages)
            {
                var (prepared, _) = PreparePage(src, options);
                preparedPages.Add(prepared);
                ownsFlags.Add(!ReferenceEquals(prepared, src));

                var regions = _layoutDetector.Detect(prepared, options);
                var tokens = regions.SelectMany(r => r.Rows).SelectMany(row => row.Words).ToList();
                streams.Add(new PageReflower.SourceTokenStream(idx, tokens));
                idx++;
            }

            if (preparedPages.Count == 0)
            {
                return [];
            }

            var layouts = PageReflower.Reflow(streams, options);
            return PageRenderer.RenderPages(preparedPages, layouts, options);
        }
        finally
        {
            for (int i = 0; i < preparedPages.Count; i++)
            {
                if (ownsFlags[i])
                {
                    preparedPages[i].Dispose();
                }
            }
        }
    }

    private static (SKBitmap prepared, double skewDegrees) PreparePage(SKBitmap source, ReflowOptions options)
    {
        if (!options.AutoStraighten)
        {
            return (source, 0.0);
        }

        var initialGray = GrayBitmap.FromSKBitmap(source);
        double skew = initialGray.EstimateSkewAngle(options.WhiteThreshold, options.MaxStraightenDegrees);
        if (Math.Abs(skew) < 0.08)
        {
            return (source, 0.0);
        }

        var rotated = GrayBitmap.RotateBitmap(source, -skew);
        return (rotated, skew);
    }
}
