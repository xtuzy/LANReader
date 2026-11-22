using K2PdfOpt.Core;
using K2PdfOpt.Utils;

namespace K2PdfOpt.Analysis;

public sealed class LineMetrics
{
    public int Index { get; set; }
    public int Left { get; set; }
    public int Top { get; set; }
    public int Right { get; set; }
    public int Bottom { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public int Baseline { get; set; }
    public double XHeight { get; set; }
    public double CapHeight { get; set; }
    public double RowPitch { get; set; }
    public string Justification { get; set; } = "left";
    public bool Indented { get; set; }
    public bool ShortLine { get; set; }
    public bool EndsParagraph { get; set; }
    public bool ParagraphStart { get; set; }
    public bool Centered { get; set; }
    public int GapBefore { get; set; }
}

public sealed class MultilineParams
{
    public int FirstLine { get; set; }
    public int LastLine { get; set; }
    public double MedianWidth { get; set; }
    public double MedianXHeight { get; set; }
    public double MedianCapHeight { get; set; }
    public double MedianRowPitch { get; set; }
    public bool RaggedRight { get; set; }
    public List<LineMetrics> Lines { get; set; } = [];
}

/// <summary>Image-derived counterpart of k2proc.c multiline_params_calculate.</summary>
public static class multiline
{
    private static double Median(IEnumerable<double> values)
    {
        var a = values.Order().ToArray();
        if (a.Length == 0) return 0;
        int m = a.Length / 2;
        return a.Length % 2 == 1 ? a[m] : (a[m - 1] + a[m]) / 2.0;
    }

    private static double Percentile(IEnumerable<double> values, double percentile)
    {
        var a = values.Order().ToArray();
        if (a.Length == 0) return 0;
        double index = (a.Length - 1) * percentile / 100.0;
        int lo = (int)Math.Floor(index), hi = (int)Math.Ceiling(index);
        return a[lo] + (a[hi] - a[lo]) * (index - lo);
    }

    public static MultilineParams multiline_params_calculate(byte[,] gray, IReadOnlyList<TextRow> inputRows,
        int threshold = 180, bool centered = false)
    {
        if (inputRows.Count == 0) return new MultilineParams { FirstLine = 0, LastLine = -1, RaggedRight = true };
        var rows = inputRows.OrderBy(r => (r.R1 + r.R2) / 2.0).ToList();
        var provisional = new List<LineMetrics>();
        for (int i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            int x1 = Math.Clamp(row.C1, 0, gray.GetLength(1) - 1), x2 = Math.Clamp(row.C2, 0, gray.GetLength(1) - 1);
            int y1 = Math.Clamp(row.R1, 0, gray.GetLength(0) - 1), y2 = Math.Clamp(row.R2, 0, gray.GetLength(0) - 1);
            int rh = y2 - y1 + 1, rw = x2 - x1 + 1;
            var ink = new byte[rh, rw];
            var yp = new int[rh]; var xp = new int[rw];
            int minX = rw, maxX = -1, minY = rh, maxY = -1;
            for (int y = 0; y < rh; y++) for (int x = 0; x < rw; x++)
            {
                if (gray[y1 + y, x1 + x] >= threshold) continue;
                ink[y, x] = 1; yp[y]++; xp[x]++;
                minX = Math.Min(minX, x); maxX = Math.Max(maxX, x); minY = Math.Min(minY, y); maxY = Math.Max(maxY, y);
            }
            if (maxX < 0 || maxY < 0) continue;
            var activeY = Enumerable.Range(0, rh).Where(y => yp[y] > 0).ToArray();
            // Estimate baseline from substantial ink rows. Sparse punctuation descenders
            // should not dominate the baseline estimate.
            int baselineLocal = activeY[^1];
            if (activeY.Length >= 4)
            {
                int meaningfulThreshold = Math.Max(1, (int)Math.Ceiling(yp.Max() * .16));
                var meaningful = activeY.Where(y => yp[y] >= meaningfulThreshold).ToArray();
                if (meaningful.Length > 0) baselineLocal = meaningful[^1];
            }
            var cc = BinaryImageUtils.ConnectedComponents(ink);
            var heights = cc.Components.Where(c => c.Area >= 2 && c.Width <= rw * .8).Select(c => (double)c.Height).ToArray();
            double xheight = heights.Length > 0 ? Percentile(heights, 50) : activeY.Length;
            double capheight = heights.Length > 0 ? Percentile(heights, 85) : xheight;
            row.RowBase = y1 + baselineLocal;
            row.RowHeight = maxY - minY + 1;
            row.LcHeight = Math.Max(1, (int)Math.Round(xheight));
            row.H5050 = Math.Max(1, (int)Math.Round(xheight));
            row.CapHeight = Math.Max(1, (int)Math.Round(capheight));
            provisional.Add(new LineMetrics
            {
                Index = i, Left = x1 + minX, Top = y1 + minY, Right = x1 + maxX, Bottom = y1 + maxY,
                Width = maxX - minX + 1, Height = maxY - minY + 1, Baseline = y1 + baselineLocal,
                XHeight = xheight, CapHeight = capheight
            });
        }
        if (provisional.Count == 0) return new MultilineParams { FirstLine = 0, LastLine = -1, RaggedRight = true };
        double medWidth = Median(provisional.Select(x => (double)x.Width));
        double medLeft = Median(provisional.Select(x => (double)x.Left));
        double medRight = Median(provisional.Select(x => (double)x.Right));
        double medX = Median(provisional.Select(x => x.XHeight));
        double medCap = Median(provisional.Select(x => x.CapHeight));
        var pitches = provisional.Zip(provisional.Skip(1), (a, b) => (double)(b.Baseline - a.Baseline)).Where(v => v > 0).ToArray();
        double medPitch = pitches.Length > 0 ? Median(pitches) : Median(provisional.Select(x => (double)x.Height));
        double leftTol = Math.Max(3.0, medWidth * .035);
        double rightTol = Math.Max(3.0, medWidth * .035);
        double centerReference = (medLeft + medRight) / 2.0;
        var leftEdges = provisional.Select(x => (double)x.Left).Order().ToArray();
        double bodyLeft = leftEdges.Length >= 3
            ? leftEdges.Take(Math.Max(1, (int)Math.Ceiling(leftEdges.Length * .70))).Average()
            : medLeft;
        double indentThreshold = Math.Max(5.0, medX * .65);

        for (int i = 0; i < provisional.Count; i++)
        {
            var line = provisional[i];
            bool centeredLine = centered ||
                (Math.Abs((line.Left + line.Right) / 2.0 - centerReference) <= Math.Max(4.0, medWidth * .025)
                 && Math.Abs(line.Left - medLeft) > leftTol
                 && Math.Abs(line.Right - medRight) > rightTol);
            if (centeredLine) line.Justification = "center";
            else if (Math.Abs(line.Right - medRight) <= rightTol && Math.Abs(line.Left - medLeft) > leftTol) line.Justification = "right";
            else line.Justification = "left";
            line.Centered = centeredLine;
            line.Indented = line.Left > bodyLeft + indentThreshold;
            line.ParagraphStart = line.Indented || centeredLine;
            line.ShortLine = line.Width < medWidth * .72;
            line.RowPitch = i + 1 < provisional.Count ? provisional[i + 1].Baseline - line.Baseline : medPitch;
            line.GapBefore = i == 0 ? 0 : Math.Max(0, line.Top - provisional[i - 1].Bottom - 1);
            line.EndsParagraph = line.ShortLine && !centeredLine;
        }
        var rights = provisional.Select(x => (double)x.Right).ToArray();
        double mean = rights.Average();
        double std = Math.Sqrt(rights.Select(x => (x - mean) * (x - mean)).Average());
        bool ragged = std > Math.Max(4.0, medWidth * .035);
        return new MultilineParams
        {
            FirstLine = 0, LastLine = provisional.Count - 1, MedianWidth = medWidth,
            MedianXHeight = medX, MedianCapHeight = medCap, MedianRowPitch = medPitch,
            RaggedRight = ragged, Lines = provisional
        };
    }
}
