using SkiaSharp;

namespace K2Reflow;

/// <summary>
/// 使用 SkiaSharp 将重排布局渲染为高清晰度输出位图，并支持生成调试标注图。
/// </summary>
internal static class PageRenderer
{
    public static List<SKBitmap> RenderPages(
        IReadOnlyList<SKBitmap> sourcePages,
        IReadOnlyList<ReflowedPageLayout> layouts,
        ReflowOptions options)
    {
        var results = new List<SKBitmap>(layouts.Count);
        using var colorFilter = CreateToneFilter(options.Contrast, options.Gamma);

        foreach (var layout in layouts)
        {
            var outBmp = new SKBitmap(options.OutputWidthPx, options.OutputHeightPx, SKColorType.Bgra8888, SKAlphaType.Premul);
            using var canvas = new SKCanvas(outBmp);
            canvas.Clear(options.BackgroundColor);

            using var paint = new SKPaint
            {
                IsAntialias = true,
                FilterQuality = SKFilterQuality.High,
                ColorFilter = colorFilter
            };

            foreach (var p in layout.Placements)
            {
                var srcBmp = sourcePages[p.SourcePageIndex];
                var srcRect = new SKRect(p.SourceRect.X, p.SourceRect.Y, p.SourceRect.Right, p.SourceRect.Bottom);
                var dstRect = new SKRect(p.DestX, p.DestY, p.DestX + p.DestWidth, p.DestY + p.DestHeight);
                canvas.DrawBitmap(srcBmp, srcRect, dstRect, paint);
            }

            results.Add(outBmp);
        }

        return results;
    }

    /// <summary>
    /// 生成类似 k2pdfopt -sm 的源页面调试标注图：红框=栏区域，绿框=文本行/图，蓝框=词块。
    /// </summary>
    public static SKBitmap RenderMarkedSource(SKBitmap source, List<PageRegion> regions)
    {
        var marked = new SKBitmap(source.Width, source.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(marked);
        canvas.DrawBitmap(source, 0, 0);

        using var regionPaint = new SKPaint
        {
            Style = SKPaintStyle.Stroke,
            Color = new SKColor(220, 40, 40, 220),
            StrokeWidth = 2.5f
        };
        using var rowPaint = new SKPaint
        {
            Style = SKPaintStyle.Stroke,
            Color = new SKColor(30, 170, 60, 200),
            StrokeWidth = 1.5f
        };
        using var wordPaint = new SKPaint
        {
            Style = SKPaintStyle.Stroke,
            Color = new SKColor(30, 100, 230, 180),
            StrokeWidth = 1.0f
        };

        foreach (var region in regions)
        {
            canvas.DrawRect(ToSKRect(region.Bounds), regionPaint);
            foreach (var row in region.Rows)
            {
                canvas.DrawRect(ToSKRect(row.Bounds), rowPaint);
                foreach (var word in row.Words)
                {
                    canvas.DrawRect(ToSKRect(word.SourceRect), wordPaint);
                }
            }
        }

        return marked;
    }

    private static SKRect ToSKRect(RectI r) => new(r.X, r.Y, r.Right, r.Bottom);

    private static SKColorFilter? CreateToneFilter(float contrast, float gamma)
    {
        if (Math.Abs(contrast - 1.0f) < 1e-3 && Math.Abs(gamma - 1.0f) < 1e-3)
        {
            return null;
        }

        byte[] alpha = new byte[256];
        byte[] lut = new byte[256];
        for (int i = 0; i < 256; i++)
        {
            alpha[i] = (byte)i;

            double v = i / 255.0;
            if (Math.Abs(gamma - 1.0f) >= 1e-3)
            {
                v = Math.Pow(v, gamma);
            }
            if (Math.Abs(contrast - 1.0f) >= 1e-3)
            {
                v = (v - 0.5) * contrast + 0.5;
            }
            int clamped = (int)Math.Round(Math.Clamp(v * 255.0, 0.0, 255.0));
            lut[i] = (byte)clamped;
        }

        return SKColorFilter.CreateTable(alpha, lut, lut, lut);
    }
}
