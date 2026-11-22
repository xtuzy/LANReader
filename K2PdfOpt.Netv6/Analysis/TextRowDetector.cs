using SkiaSharp;
using K2PdfOpt.NETv6.Core;

namespace K2PdfOpt.NETv6.Analysis;

/// <summary>
/// Finds horizontal text bands using row-wise foreground counts. This follows the
/// same projection/run structure as k2pdfopt's bmpregion_find_textrows, while the
/// more advanced adaptive-aperture, double-row and defect heuristics remain TODO.
/// </summary>
public sealed class TextRowDetector
{
    public TextRows Find(BmpRegion region, byte threshold = 190, int minimumInkPixels = 1,
        double minimumRowHeightFraction = 0.004, bool removeSmallDefects = true)
    {
        ArgumentNullException.ThrowIfNull(region);
        var bitmap = region.Bitmap;
        var rowInk = new int[region.Height];
        var rowLeft = Enumerable.Repeat(region.Width, region.Height).ToArray();
        var rowRight = Enumerable.Repeat(-1, region.Height).ToArray();

        // One scan produces row counts and horizontal extents, avoiding repeated GetPixel scans.
        for (var y = region.R1; y <= region.R2; y++)
        for (var x = region.C1; x <= region.C2; x++)
        {
            var color = bitmap.GetPixel(x, y);
            var alpha = color.Alpha / 255f;
            var luminance = 0.299f * (color.Red * alpha + 255f * (1 - alpha))
                          + 0.587f * (color.Green * alpha + 255f * (1 - alpha))
                          + 0.114f * (color.Blue * alpha + 255f * (1 - alpha));
            if (luminance >= threshold) continue;
            var iy = y - region.R1;
            rowInk[iy]++;
            rowLeft[iy] = Math.Min(rowLeft[iy], x - region.C1);
            rowRight[iy] = Math.Max(rowRight[iy], x - region.C1);
        }

        var minInk = Math.Max(1, minimumInkPixels);
        var bands = new List<(int Top, int Bottom)>();
        var start = -1;
        for (var y = 0; y <= rowInk.Length; y++)
        {
            var active = y < rowInk.Length && rowInk[y] >= minInk;
            if (active && start < 0) start = y;
            else if (!active && start >= 0)
            {
                bands.Add((start, y - 1));
                start = -1;
            }
        }

        // Suppress isolated single-row scan noise, but retain short accents/diacritics
        // when they touch a neighboring ink band (bands are already merged in that case).
        var rows = new TextRows();
        foreach (var (top, bottom) in bands)
        {
            var h = bottom - top + 1;
            var minHeight = Math.Max(1, (int)Math.Floor(region.Height * minimumRowHeightFraction));
            var count = 0;
            var left = region.Width;
            var right = -1;
            for (var y = top; y <= bottom; y++)
            {
                count += rowInk[y];
                left = Math.Min(left, rowLeft[y]);
                right = Math.Max(right, rowRight[y]);
            }
            if (right < left || (h < minHeight && count < minInk * 2)) continue;
            rows.Add(new TextRow(left, top, right, bottom, count));
        }

        rows = rows.WithComputedGaps();
        return removeSmallDefects ? rows.RemoveSmallDefects() : rows;
    }
}
