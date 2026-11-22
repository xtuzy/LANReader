using SkiaSharp;
using K2PdfOpt.NETv6.Analysis;
using K2PdfOpt.NETv6.Core;

namespace K2PdfOpt.NETv6.Layout;

/// <summary>Composes detected source line bands onto a target bitmap.</summary>
internal sealed class BitmapReflow
{
    public SKBitmap Compose(SKBitmap source, PageAnalysis analysis, K2PdfOptOptions options)
    {
        var output = new SKBitmap(new SKImageInfo(options.OutputWidth, options.OutputHeight,
            SKColorType.Rgba8888, SKAlphaType.Premul));
        using var canvas = new SKCanvas(output);
        canvas.Clear(options.BackgroundColor);

        var usableWidth = options.OutputWidth - options.MarginLeft - options.MarginRight;
        var usableHeight = options.OutputHeight - options.MarginTop - options.MarginBottom;
        if (usableWidth <= 0 || usableHeight <= 0) throw new ArgumentOutOfRangeException(nameof(options), "Margins exceed output dimensions.");
        if (analysis.TextLines.Count == 0) return output;

        // Preserve line order for this first vertical-flow implementation.
        // The next milestone replaces this with k2pdfopt's region/column ordering,
        // line-spacing analysis and word-level wrap logic.
        var scale = options.PreserveSourceScale ? 1f : Math.Min(1f, usableWidth / (float)source.Width);
        var targetLineHeight = 0f;
        var lineScales = analysis.TextLines.Select(r => Math.Min(scale, usableWidth / (float)r.Width)).ToArray();
        var estimated = analysis.TextLines.Select((r, i) => r.Height * lineScales[i] + Math.Max(2, r.Height * lineScales[i] * 0.35f)).Sum();
        if (estimated > usableHeight) scale *= usableHeight / estimated;

        var y = (float)options.MarginTop;
        for (var i = 0; i < analysis.TextLines.Count; i++)
        {
            var region = analysis.TextLines[i];
            var s = Math.Min(scale, usableWidth / (float)region.Width);
            var w = region.Width * s;
            var h = region.Height * s;
            if (y + h > options.OutputHeight - options.MarginBottom) break;
            using var cropped = new SKBitmap(region.Width, region.Height, source.ColorType, source.AlphaType);
            using (var c = new SKCanvas(cropped))
                c.DrawBitmap(source, region.ToRect(), new SKRect(0, 0, region.Width, region.Height));
            canvas.DrawBitmap(cropped, new SKRect(options.MarginLeft, y, options.MarginLeft + w, y + h));
            targetLineHeight = h;
            y += h + Math.Max(2, targetLineHeight * 0.35f);
        }
        canvas.Flush();
        return output;
    }
}
