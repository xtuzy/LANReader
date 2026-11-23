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
    public TextRunKind LeftRunKind { get; set; }
    public TextRunKind RightRunKind { get; set; }
    public double LocalLatinScore { get; set; }
    public double LocalCjkScore { get; set; }
    public string DecisionReason { get; set; } = "insufficient_evidence";
}

public enum TextRunKind
{
    Unknown,
    Cjk,
    Latin,
    NumericOrLatin,
    Punctuation
}

public sealed class TextRunAnalysis
{
    public int StartGlyphIndex { get; set; }
    public int EndGlyphIndex { get; set; }
    public TextRunKind Kind { get; set; }
    public string KindName => Kind.ToString();
    public double MedianWidthHeightRatio { get; set; }
    public double WidthVariation { get; set; }
    public double HeightVariation { get; set; }
    public double Confidence { get; set; }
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
    public List<TextRunAnalysis> Runs { get; set; } = [];
    public TextRunKind LeadingRunKind { get; set; } = TextRunKind.Unknown;
    public TextRunKind TrailingRunKind { get; set; } = TextRunKind.Unknown;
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

    private static TextRunKind[] ClassifyGlyphRuns(
        IReadOnlyList<(int X1, int Y1, int X2, int Y2)> boxes,
        double medianHeight)
    {
        int n = boxes.Count;
        var raw = new TextRunKind[n];
        var ratios = boxes.Select(b => (b.X2 - b.X1 + 1.0) /
            Math.Max(1.0, b.Y2 - b.Y1 + 1.0)).ToArray();
        var heights = boxes.Select(b => (double)(b.Y2 - b.Y1 + 1)).ToArray();

        for (int i = 0; i < n; i++)
        {
            // Short/tiny components are punctuation candidates; do not let them
            // decide the script of their neighbours.
            if (heights[i] < medianHeight * .48 || ratios[i] < .16)
            {
                raw[i] = TextRunKind.Punctuation;
                continue;
            }

            int lo = Math.Max(0, i - 2), hi = Math.Min(n - 1, i + 2);
            var neighborhood = Enumerable.Range(lo, hi - lo + 1)
                .Where(j => heights[j] >= medianHeight * .48 && ratios[j] >= .16)
                .Select(j => ratios[j]).Order().ToArray();
            double localRatio = neighborhood.Length == 0 ? ratios[i] :
                neighborhood[neighborhood.Length / 2];

            // A single Latin W/M or a narrow Chinese glyph should not flip a run:
            // use a five-glyph local median rather than a hard per-box decision.
            raw[i] = localRatio <= .73 ? TextRunKind.Latin :
                     localRatio >= .86 && localRatio <= 1.42 ? TextRunKind.Cjk :
                     TextRunKind.Unknown;
        }

        // Smooth isolated classifications only when both adjacent non-punctuation
        // glyphs agree. Preserve real script transitions in mixed lines.
        var smoothed = (TextRunKind[])raw.Clone();
        for (int i = 1; i + 1 < n; i++)
            if (raw[i] == TextRunKind.Unknown && raw[i - 1] == raw[i + 1] &&
                raw[i - 1] is TextRunKind.Cjk or TextRunKind.Latin)
                smoothed[i] = raw[i - 1];
        return smoothed;
    }

    private static List<TextRunAnalysis> BuildRuns(
        IReadOnlyList<(int X1, int Y1, int X2, int Y2)> boxes,
        TextRunKind[] kinds)
    {
        var runs = new List<TextRunAnalysis>();
        int i = 0;
        while (i < kinds.Length)
        {
            int start = i;
            TextRunKind kind = kinds[i];
            int end = i;
            while (end + 1 < kinds.Length && kinds[end + 1] == kind) end++;
            var widths = Enumerable.Range(start, end - start + 1)
                .Select(j => (double)(boxes[j].X2 - boxes[j].X1 + 1)).ToArray();
            var heights = Enumerable.Range(start, end - start + 1)
                .Select(j => (double)(boxes[j].Y2 - boxes[j].Y1 + 1)).ToArray();
            var ratios = widths.Zip(heights, (w, h) => w / Math.Max(1, h)).ToArray();
            runs.Add(new TextRunAnalysis
            {
                StartGlyphIndex = start,
                EndGlyphIndex = end,
                Kind = kind,
                MedianWidthHeightRatio = Median(ratios),
                WidthVariation = Cv(widths),
                HeightVariation = Cv(heights),
                Confidence = kind == TextRunKind.Unknown ? .25 :
                    kind == TextRunKind.Punctuation ? .45 :
                    Math.Clamp(Math.Abs(Median(ratios) - (kind == TextRunKind.Cjk ? 1.0 : .5)) / .5, .35, .95)
            });
            i = end + 1;
        }
        return runs;
    }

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

        // Classify local runs first. Unlike the previous implementation, the gap
        // decision below does not depend on the whole-row CJK/Latin label.
        var glyphKinds = ClassifyGlyphRuns(boxes, Math.Max(1, medianHeight));
        result.Runs = BuildRuns(boxes, glyphKinds);
        // Ignore punctuation at the seam when choosing the neighbouring text run.
        // A comma/period at the physical row edge must not hide that the text itself
        // is Latin (or CJK). Hyphen suppression is handled separately below.
        result.LeadingRunKind = glyphKinds.FirstOrDefault(k => k != TextRunKind.Punctuation);
        result.TrailingRunKind = glyphKinds.LastOrDefault(k => k != TextRunKind.Punctuation);

        // Detect word spaces from local geometry. The baseline is the row's own
        // median inter-glyph gap; a candidate must also exceed a fraction of glyph
        // height. This is deliberately conservative for CJK, where normal tracking
        // can be generous. Unknown/mixed boundaries retain their measured gap.
        double ordinaryGap = Median(gaps.Where(g => g > 0).Select(g => (double)g));
        double localWordThreshold = Math.Max(medianHeight * .24, ordinaryGap * 1.75);
        for (int i = 0; i < gaps.Count; i++)
        {
            double normalized = gaps[i] / Math.Max(1, medianHeight);
            var leftKind = glyphKinds[i];
            var rightKind = glyphKinds[i + 1];
            // A comma/period belongs to the preceding token. For the gap after
            // punctuation, inspect the preceding text glyph so "word, next" can
            // still be recognized as a word boundary. Never treat the gap before
            // punctuation as a word separator.
            var semanticLeftKind = leftKind == TextRunKind.Punctuation && i > 0
                ? glyphKinds[i - 1] : leftKind;
            bool bothCjk = semanticLeftKind == TextRunKind.Cjk && rightKind == TextRunKind.Cjk;
            bool hasLatin = semanticLeftKind is TextRunKind.Latin or TextRunKind.NumericOrLatin ||
                            rightKind is TextRunKind.Latin or TextRunKind.NumericOrLatin;
            bool punctuationBoundary = rightKind == TextRunKind.Punctuation ||
                                       (leftKind == TextRunKind.Punctuation && i == 0);
            bool strongLargeGap = gaps[i] >= localWordThreshold && normalized >= .24;
            GapKind kind;
            string reason;
            if (bothCjk)
            {
                kind = GapKind.Character;
                reason = "cjk_to_cjk_no_word_separator";
            }
            else if (strongLargeGap && hasLatin && !punctuationBoundary)
            {
                kind = GapKind.Word;
                reason = "large_gap_between_latin_run_glyphs_or_after_punctuation";
            }
            else if (normalized < .16)
            {
                kind = GapKind.Character;
                reason = "small_local_gap";
            }
            else
            {
                kind = GapKind.Ambiguous;
                reason = "mixed_or_insufficient_local_evidence_preserve_gap";
            }

            result.Gaps.Add(new GlyphGapAnalysis
            {
                LeftGlyphIndex = i,
                RightGlyphIndex = i + 1,
                SourceGap = gaps[i],
                Kind = kind,
                NormalizedGap = normalized,
                LeftRunKind = leftKind,
                RightRunKind = rightKind,
                LocalLatinScore = hasLatin ? .75 : .15,
                LocalCjkScore = bothCjk ? .85 : leftKind == TextRunKind.Cjk || rightKind == TextRunKind.Cjk ? .55 : .15,
                DecisionReason = reason
            });
        }

        // k2pdfopt's default automatic word-space lower bound is about 0.20 of
        // lowercase-o height. Here x-height is approximated by median body glyph
        // height because there is no OCR/font model.
        result.EstimatedWordGap = Math.Max(1, medianHeight * .24);
        return result;
    }

    /// <summary>
    /// Join two wrapped source rows using the local script evidence at the seam.
    /// Whole-row labels are intentionally not used: a mixed row may end in Latin
    /// while the next row begins with Latin, or vice versa.
    /// </summary>
    public static int GetLineJoinGap(TextLayoutAnalysis previous, TextLayoutAnalysis current,
        bool previousEndsWithHyphenLikeMark, double scale)
    {
        if (previousEndsWithHyphenLikeMark) return 0;
        var left = previous.TrailingRunKind;
        var right = current.LeadingRunKind;
        if (left == TextRunKind.Cjk && right == TextRunKind.Cjk) return 0;

        // Edge glyphs can be unusual (capital I, narrow l, punctuation), so also
        // consult each row's geometry score as a fallback. This is deliberately
        // stricter than simply seeing one Latin-like glyph: both sides must show
        // meaningful Latin evidence and neither side may be strongly CJK-dominant.
        bool leftLatin = left is TextRunKind.Latin or TextRunKind.NumericOrLatin ||
            (left == TextRunKind.Unknown && previous.LatinScore >= .50 && previous.CjkScore < .72);
        bool rightLatin = right is TextRunKind.Latin or TextRunKind.NumericOrLatin ||
            (right == TextRunKind.Unknown && current.LatinScore >= .50 && current.CjkScore < .72);
        bool latinSeam = leftLatin && rightLatin;
        if (!latinSeam) return 0;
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
