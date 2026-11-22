using K2PdfOpt.NETv6.Core;

namespace K2PdfOpt.NETv6.Analysis;

/// <summary>
/// Estimates paragraph starts, short final lines and line justification from the
/// geometry of detected text rows. It is intentionally conservative: a line is
/// classified as centered/right-aligned only when the relevant edge/center is stable.
/// </summary>
public sealed class MultilineLayoutAnalyzer
{
    public MultilineLayoutAnalysis Analyze(TextRows sourceRows, int firstRow = 0, int? lastRow = null)
    {
        ArgumentNullException.ThrowIfNull(sourceRows);
        if (firstRow < 0 || firstRow > sourceRows.Count) throw new ArgumentOutOfRangeException(nameof(firstRow));
        var end = Math.Min(lastRow ?? (sourceRows.Count - 1), sourceRows.Count - 1);
        if (end < firstRow) return new MultilineLayoutAnalysis([], 0, 0, 0, 0, 0, 0, 0);

        var rows = Enumerable.Range(firstRow, end - firstRow + 1).Select(i => sourceRows[i]).ToArray();
        var heights = rows.Select(r => r.Height).ToArray();
        var widths = rows.Select(r => r.Width).ToArray();
        var lefts = rows.Select(r => r.C1).ToArray();
        var rights = rows.Select(r => r.C2).ToArray();
        var medianHeight = Median(heights);
        var medianWidth = Math.Max(1, Median(widths));
        var medianLeft = Median(lefts);
        var medianRight = Median(rights);
        var medianCenter = MedianDouble(rows.Select(r => r.CenterX));
        var medianXHeight = Math.Max(1, (int)Math.Round(medianHeight * 0.55));
        var advances = rows.Skip(1).Select((r, i) => Math.Max(1, r.R1 - rows[i].R1)).ToArray();
        var medianAdvance = advances.Length == 0 ? medianHeight : Median(advances);

        var layouts = new List<TextLineLayout>(rows.Length);
        for (var i = 0; i < rows.Length; i++)
        {
            var row = rows[i];
            var isIndented = i > 0 && row.C1 - medianLeft >= Math.Max(medianXHeight, (int)Math.Round(medianWidth * 0.08));
            var shortLine = i < rows.Length - 1 && row.Width < medianWidth * 0.72;
            var justification = ClassifyJustification(rows, i, medianLeft, medianRight, medianCenter, medianWidth, medianXHeight);
            var paragraphStart = i == 0 || isIndented || (i > 0 && row.GapBefore > medianAdvance * 0.85);
            // A short line is a probable paragraph ending only when it is followed by
            // another line; the final row naturally ends its containing block.
            var endsParagraph = shortLine || i == rows.Length - 1;
            layouts.Add(new TextLineLayout(firstRow + i, justification, isIndented,
                shortLine, paragraphStart, endsParagraph, row.Width / (double)medianWidth, row.R1 + row.Height * 0.85));
        }

        return new MultilineLayoutAnalysis(layouts, medianHeight, medianAdvance, medianXHeight,
            rows.Min(r => r.C1), rows.Max(r => r.C2), medianWidth, medianCenter);
    }

    private static LineJustification ClassifyJustification(TextRow[] rows, int index,
        int medianLeft, int medianRight, double medianCenter, int medianWidth, int xHeight)
    {
        var row = rows[index];
        var tolerance = Math.Max(2, xHeight * 0.65);
        var leftStable = Math.Abs(row.C1 - medianLeft) <= tolerance;
        var rightStable = Math.Abs(row.C2 - medianRight) <= tolerance;
        var centerStable = Math.Abs(row.CenterX - medianCenter) <= tolerance;

        // Only classify lines materially narrower than the column's typical line.
        if (row.Width >= medianWidth * 0.88) return LineJustification.Left;
        if (centerStable && !leftStable && !rightStable) return LineJustification.Center;
        if (rightStable && !leftStable) return LineJustification.Right;
        return LineJustification.Left;
    }

    private static int Median(IEnumerable<int> values)
    {
        var a = values.Order().ToArray();
        if (a.Length == 0) return 0;
        var m = a.Length / 2;
        return a.Length % 2 == 0 ? (a[m - 1] + a[m]) / 2 : a[m];
    }

    private static double MedianDouble(IEnumerable<double> values)
    {
        var a = values.Order().ToArray();
        if (a.Length == 0) return 0;
        var m = a.Length / 2;
        return a.Length % 2 == 0 ? (a[m - 1] + a[m]) * 0.5 : a[m];
    }
}
