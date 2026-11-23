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



public enum TextLayoutType
{
    Unknown,
    Cjk,
    Latin,
    Mixed
}

public enum GapKind
{
    Character,
    Word,
    Ambiguous
}

public sealed class GlyphGapAnalysis
{
    public int LeftGlyphIndex { get; set; }
    public int RightGlyphIndex { get; set; }
    public int SourceGap { get; set; }
    public GapKind Kind { get; set; }
    public string KindName => Kind.ToString();
    public double NormalizedGap { get; set; }
}

/// <summary>
/// Geometry-only layout classification. It does not recognize glyph identities
/// and must not be described as OCR or language identification.
/// </summary>
public sealed class TextLayoutAnalysis
{
    public TextLayoutType Type { get; set; }
    public string TypeName => Type.ToString();
    public double LatinScore { get; set; }
    public double CjkScore { get; set; }
    public double MedianGlyphHeight { get; set; }
    public double MedianGlyphWidth { get; set; }
    public double WidthVariation { get; set; }
    public double HeightVariation { get; set; }
    public double GapVariation { get; set; }
    public double LargeGapRatio { get; set; }
    public double SquareGlyphRatio { get; set; }
    public double ShortGlyphRatio { get; set; }
    public double BaselineVariation { get; set; }
    public double EstimatedWordGap { get; set; }
    public bool HasWordGapEvidence { get; set; }
    public bool HasTrailingHyphenLikeMark { get; set; }
    public List<GlyphGapAnalysis> Gaps { get; set; } = [];
}

/// <summary>
/// Classifies line layout from glyph bounding boxes only. K2pdfopt itself does not
/// classify CJK/Latin: it detects word gaps relative to lcheight. This analyzer is
/// an additional heuristic for choosing how to join source rows in mixed-language
/// image reflow. It deliberately reports confidence scores and gap evidence.
/// </summary>
public static class TextLayoutAnalyzer
{
    private static double Median(IEnumerable<double> values)
    {
        var a = values.Where(double.IsFinite).Order().ToArray();
        if (a.Length == 0) return 0;
        int m = a.Length / 2;
        return a.Length % 2 == 1 ? a[m] : (a[m - 1] + a[m]) * .5;
    }

    private static double Cv(IEnumerable<double> values)
    {
        var a = values.Where(v => v > 0 && double.IsFinite(v)).ToArray();
        if (a.Length < 2) return 0;
        double mean = a.Average();
        if (mean <= 0) return 0;
        double variance = a.Sum(v => (v - mean) * (v - mean)) / a.Length;
        return Math.Sqrt(variance) / mean;
    }

    private static double Saturate(double value) => Math.Clamp(value, 0, 1);

    public static TextLayoutAnalysis Analyze(
        IReadOnlyList<(int X1, int Y1, int X2, int Y2)> boxes,
        IReadOnlyList<float> localBaselines,
        int rowHeight)
    {
        var result = new TextLayoutAnalysis();
        if (boxes.Count == 0) return result;

        var widths = boxes.Select(b => (double)(b.X2 - b.X1 + 1)).ToArray();
        var heights = boxes.Select(b => (double)(b.Y2 - b.Y1 + 1)).ToArray();
        double medianHeight = Median(heights);
        double medianWidth = Median(widths);
        result.MedianGlyphHeight = medianHeight;
        result.MedianGlyphWidth = medianWidth;

        // Ignore punctuation-like short components and very wide rules when
        // estimating the body glyph width/height distributions.
        var body = Enumerable.Range(0, boxes.Count)
            .Where(i => heights[i] >= Math.Max(2, medianHeight * .52) &&
                        widths[i] <= Math.Max(8, medianHeight * 1.8))
            .ToArray();
        if (body.Length == 0) body = Enumerable.Range(0, boxes.Count).ToArray();

        result.WidthVariation = Cv(body.Select(i => widths[i]));
        result.HeightVariation = Cv(body.Select(i => heights[i]));
        result.SquareGlyphRatio = body.Length == 0 ? 0 :
            body.Count(i => Math.Abs(widths[i] / Math.Max(1, heights[i]) - 1.0) <= .28) / (double)body.Length;
        result.ShortGlyphRatio = heights.Length == 0 ? 0 :
            heights.Count(h => h < medianHeight * .68) / (double)heights.Length;

        var gaps = new List<int>();
        for (int i = 1; i < boxes.Count; i++)
            gaps.Add(Math.Max(0, boxes[i].X1 - boxes[i - 1].X2 - 1));
        double positiveMedianGap = Median(gaps.Where(g => g > 0).Select(g => (double)g));
        double gapThreshold = Math.Max(positiveMedianGap * 1.8, medianHeight * .22);
        var positiveGaps = gaps.Where(g => g > 0).Select(g => (double)g).ToArray();
        result.GapVariation = Cv(positiveGaps);
        result.LargeGapRatio = positiveGaps.Length == 0 ? 0 :
            positiveGaps.Count(g => g >= gapThreshold) / (double)positiveGaps.Length;
        result.HasWordGapEvidence = positiveGaps.Length >= 3 &&
            positiveGaps.Count(g => g >= Math.Max(gapThreshold, medianHeight * .28)) >= 1;

        // A stable baseline with both above-baseline and below-baseline bodies is
        // more common in Latin text (ascenders/descenders), but not conclusive.
        var baselineResiduals = new List<double>();
        if (localBaselines.Count == boxes.Count)
        {
            for (int i = 0; i < boxes.Count; i++)
                baselineResiduals.Add(localBaselines[i] - boxes[i].Y2);
        }
        result.BaselineVariation = Cv(baselineResiduals.Select(v => Math.Abs(v)));

        // A final short, wide, thin component is only a hyphen-like mark, not proof.
        int last = boxes.Count - 1;
        result.HasTrailingHyphenLikeMark =
            widths[last] >= Math.Max(4, heights[last] * 1.45) &&
            heights[last] <= Math.Max(3, medianHeight * .34);

        // Geometry scores. These are intentionally conservative: ordinary Latin
        // lines without enough spacing/height variation remain Unknown, not falsely
        // labelled as Latin. CJK square-cell regularity contributes in the opposite
        // direction. Scores are useful diagnostics, not probabilities.
        double widthEvidence = Saturate(result.WidthVariation / .48);
        double heightEvidence = Saturate(result.HeightVariation / .34);
        double gapEvidence = Saturate(result.LargeGapRatio * 1.8) *
                             (result.HasWordGapEvidence ? 1.0 : .45);
        double shortEvidence = Saturate(result.ShortGlyphRatio / .32);
        double baselineEvidence = Saturate(result.BaselineVariation / .45);

        result.LatinScore = Saturate(
            .28 * widthEvidence +
            .20 * heightEvidence +
            .24 * gapEvidence +
            .16 * shortEvidence +
            .12 * baselineEvidence);

        double uniformWidthEvidence = 1.0 - Saturate(result.WidthVariation / .55);
        double uniformHeightEvidence = 1.0 - Saturate(result.HeightVariation / .45);
        double noWordGapEvidence = 1.0 - Saturate(result.LargeGapRatio * 2.0);
        result.CjkScore = Saturate(
            .42 * result.SquareGlyphRatio +
            .23 * uniformWidthEvidence +
            .20 * uniformHeightEvidence +
            .15 * noWordGapEvidence);

        if (result.LatinScore >= .58 && result.CjkScore < .58)
            result.Type = TextLayoutType.Latin;
        else if (result.CjkScore >= .64 && result.LatinScore < .52)
            result.Type = TextLayoutType.Cjk;
        else if (result.LatinScore >= .42 && result.CjkScore >= .42)
            result.Type = TextLayoutType.Mixed;
        else
            result.Type = TextLayoutType.Unknown;

        // Preserve measured gaps. The analyzer labels them; it does not insert
        // artificial spaces into CJK text. Latin word gaps are normalized to body
        // glyph height, mirroring k2pdfopt's lcheight-relative threshold strategy.
        for (int i = 0; i < gaps.Count; i++)
        {
            double normalized = gaps[i] / Math.Max(1, medianHeight);
            GapKind kind = GapKind.Ambiguous;
            if (result.Type == TextLayoutType.Cjk)
                kind = GapKind.Character;
            else if (result.Type == TextLayoutType.Latin && normalized >= .28)
                kind = GapKind.Word;
            else if (result.Type == TextLayoutType.Latin && normalized < .28)
                kind = GapKind.Character;
            else if (result.Type == TextLayoutType.Mixed && normalized >= .34 && result.HasWordGapEvidence)
                kind = GapKind.Word;
            else if (result.Type == TextLayoutType.Mixed && normalized < .20)
                kind = GapKind.Character;

            result.Gaps.Add(new GlyphGapAnalysis
            {
                LeftGlyphIndex = i,
                RightGlyphIndex = i + 1,
                SourceGap = gaps[i],
                Kind = kind,
                NormalizedGap = normalized
            });
        }

        // k2pdfopt's default automatic word-space lower bound is about 0.20 of
        // lowercase-o height. Here x-height is approximated by median body glyph
        // height because there is no OCR/font model.
        result.EstimatedWordGap = result.Type switch
        {
            TextLayoutType.Latin => Math.Max(1, medianHeight * .25),
            TextLayoutType.Mixed when result.HasWordGapEvidence => Math.Max(1, medianHeight * .22),
            _ => 0
        };
        return result;
    }

    /// <summary>Spacing inserted between two source rows when their text streams merge.</summary>
    public static int GetLineJoinGap(TextLayoutAnalysis previous, TextLayoutAnalysis current,
        bool previousEndsWithHyphenLikeMark, double scale)
    {
        if (previousEndsWithHyphenLikeMark) return 0; // likely word split with hyphen
        bool latinContinuation = previous.Type == TextLayoutType.Latin && current.Type == TextLayoutType.Latin;
        bool mixedWithGapEvidence =
            (previous.Type == TextLayoutType.Mixed || current.Type == TextLayoutType.Mixed) &&
            (previous.HasWordGapEvidence || current.HasWordGapEvidence);
        if (!latinContinuation && !mixedWithGapEvidence) return 0;
        return Math.Max(0, (int)Math.Round(
            Math.Max(previous.EstimatedWordGap, current.EstimatedWordGap) * scale));
    }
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
