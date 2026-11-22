using SkiaSharp;
using K2PdfOpt.NETv6.Core;

namespace K2PdfOpt.NETv6.Analysis;

/// <summary>
/// Finds ink bounds, text-line bands and candidate columns from a scanned page.
/// This is the first bitmap-only porting layer; thresholds are intentionally
/// exposed because matching k2pdfopt's full heuristics requires subsequent stages.
/// </summary>
public sealed class PageAnalyzer
{
    public PageAnalysis Analyze(SKBitmap source, K2PdfOptOptions options)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(options);
        if (source.Width <= 0 || source.Height <= 0) throw new ArgumentException("Bitmap is empty.", nameof(source));

        var (rows, columns) = InkProjection.Calculate(source, options.Threshold);
        var rowRuns = InkProjection.Runs(rows, options.MinimumRowInk);
        if (rowRuns.Count == 0)
            return new PageAnalysis(null, [], [], rows, columns);

        var inkBounds = new PixelRegion(
            columns.Select((v, i) => (v, i)).Where(x => x.v > 0).Min(x => x.i),
            rowRuns[0].Start,
            columns.Select((v, i) => (v, i)).Where(x => x.v > 0).Max(x => x.i),
            rowRuns[^1].End);

        var lineBands = new List<PixelRegion>(rowRuns.Count);
        foreach (var (top, bottom) in rowRuns)
        {
            var left = source.Width - 1;
            var right = 0;
            for (var y = top; y <= bottom; y++)
            for (var x = 0; x < source.Width; x++)
            {
                var c = source.GetPixel(x, y);
                var a = c.Alpha / 255f;
                var luma = 0.299f * (c.Red * a + 255f * (1 - a))
                         + 0.587f * (c.Green * a + 255f * (1 - a))
                         + 0.114f * (c.Blue * a + 255f * (1 - a));
                if (luma < options.Threshold) { left = Math.Min(left, x); right = Math.Max(right, x); }
            }
            if (right >= left) lineBands.Add(new PixelRegion(left, top, right, bottom));
        }

        var columnsFound = options.DetectColumns ? DetectColumns(columns, inkBounds) : [inkBounds];
        return new PageAnalysis(inkBounds, lineBands, columnsFound, rows, columns);
    }

    private static List<PixelRegion> DetectColumns(int[] projection, PixelRegion bounds)
    {
        // Wide empty vertical gutters are candidate column boundaries. The gap
        // must be at least 1.5% of page width and span the ink bounds.
        var minGap = Math.Max(8, (int)Math.Round(bounds.Width * 0.015));
        var gaps = new List<(int Left, int Right)>();
        var x = bounds.Left;
        while (x <= bounds.Right)
        {
            if (projection[x] != 0) { x++; continue; }
            var start = x;
            while (x <= bounds.Right && projection[x] == 0) x++;
            if (x - start >= minGap) gaps.Add((start, x - 1));
        }
        if (gaps.Count == 0) return [bounds];
        var regions = new List<PixelRegion>();
        var left = bounds.Left;
        foreach (var gap in gaps)
        {
            if (gap.Left - left >= 20)
                regions.Add(new PixelRegion(left, bounds.Top, gap.Left - 1, bounds.Bottom));
            left = gap.Right + 1;
        }
        if (bounds.Right - left >= 20)
            regions.Add(new PixelRegion(left, bounds.Top, bounds.Right, bounds.Bottom));
        return regions.Count > 1 ? regions : [bounds];
    }
}

public sealed record PageAnalysis(
    PixelRegion? InkBounds,
    IReadOnlyList<PixelRegion> TextLines,
    IReadOnlyList<PixelRegion> Columns,
    int[] RowProjection,
    int[] ColumnProjection);
