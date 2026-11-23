using System.Text.Json;
using K2PdfOpt.Analysis;
using K2PdfOpt.Core;
using K2PdfOpt.Utils;
using SkiaSharp;

namespace K2PdfOpt.Layout;

public sealed class LayoutUnit
{
    public byte[,] Image { get; set; }
    public int GapBefore { get; set; }
    public int SourceLine { get; set; }
    public (int X1, int Y1, int X2, int Y2)? SourceBox { get; set; }
    /// <summary>Signed distance from the crop bottom to the locally estimated baseline at this glyph's X position.</summary>
    public float BottomOffset { get; set; }
    /// <summary>Scaled source glyph-top offset from its source row top, including seam alignment.</summary>
    public float TopOffset { get; set; }
    /// <summary>Estimated source baseline Y at this glyph's horizontal center (page coordinates).</summary>
    public float SourceLocalBaseline { get; set; }
    public int SourceRowHeight { get; set; }
    /// <summary>Latin words are atomic wrapping units; CJK units normally contain one glyph plus attached punctuation.</summary>
    public string TokenKind { get; set; } = "glyph";
    public int GlyphCount { get; set; } = 1;
    public int Width => Image.GetLength(1);
    public int Height => Image.GetLength(0);
    public LayoutUnit(byte[,] image, int gapBefore = 0, int sourceLine = -1,
        (int X1, int Y1, int X2, int Y2)? sourceBox = null,
        float bottomOffset = 0, int sourceRowHeight = 0, float sourceLocalBaseline = 0,
        float topOffset = 0, string tokenKind = "glyph", int glyphCount = 1)
        => (Image, GapBefore, SourceLine, SourceBox, BottomOffset, SourceRowHeight, SourceLocalBaseline, TopOffset, TokenKind, GlyphCount) =
           (image, gapBefore, sourceLine, sourceBox, bottomOffset, sourceRowHeight, sourceLocalBaseline, topOffset, tokenKind, glyphCount);
}

public sealed class ParagraphBreak
{
    public int ExtraGap { get; set; }
    public int Indent { get; set; }
    public string Reason { get; set; } = "paragraph";
}

public sealed class DetectedLine
{
    public int X1 { get; set; }
    public int Y1 { get; set; }
    public int X2 { get; set; }
    public int Y2 { get; set; }
    public int InkPixels { get; set; }
    public string Kind { get; set; } = "text";
    public int Width => X2 - X1 + 1;
    public int Height => Y2 - Y1 + 1;
}

public sealed class Placement
{
    public int Unit { get; set; }
    public int Page { get; set; }
    public int X { get; set; }
    public int Y { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public int GapBefore { get; set; }
    public string TokenKind { get; set; } = "glyph";
    public int GlyphCount { get; set; } = 1;
}

public sealed class ReflowReport
{
    public string Input { get; set; } = "";
    public int[] InputSize { get; set; } = [];
    public string Output { get; set; } = "";
    public List<string> OutputPages { get; set; } = [];
    public int[] OutputSize { get; set; } = [];
    public int DetectedLineCount { get; set; }
    public int SegmentedUnitCount { get; set; }
    public int SourceGlyphCount { get; set; }
    public int WordTokenCount { get; set; }
    public int ParagraphBreakCount { get; set; }
    public List<int> UnitsPerSourceLine { get; set; } = [];
    public List<DetectedLine> SourceLineBoxes { get; set; } = [];
    public double MedianSourceLineHeight { get; set; }
    public double EffectiveScale { get; set; }
    public int TargetXHeight { get; set; }
    public int OutputLineGap { get; set; }
    public int PageCount { get; set; }
    public List<Placement> Placements { get; set; } = [];
    public List<object> Units { get; set; } = [];
    public MultilineParams MultilineAnalysis { get; set; } = new();
    public List<TextLayoutAnalysis> TextLayoutAnalyses { get; set; } = [];
    public string Method { get; set; } = "";
    public string FidelityNote { get; set; } = "";
}

public static class ReflowPage
{
    private static byte[,] RemoveRulesAndNoise(byte[,] gray, int threshold = 180)
    {
        var ink = BinaryImageUtils.Threshold(gray, threshold);
        int h = ink.GetLength(0), w = ink.GetLength(1);
        var horizontal = BinaryImageUtils.Opening(ink, Math.Max(24, w / 18), 1);
        var vertical = BinaryImageUtils.Opening(ink, 1, Math.Max(24, h / 24));
        var cleaned = new byte[h, w];
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            cleaned[y, x] = ink[y, x] != 0 && horizontal[y, x] == 0 && vertical[y, x] == 0 ? (byte)1 : (byte)0;
        int minArea = Math.Max(3, (int)(h * w * .000002));
        return BinaryImageUtils.RemoveComponents(cleaned,
            c => c.Area >= minArea && c.Width <= w * .8 && c.Height <= h * .25);
    }

    public static (List<DetectedLine> Lines, byte[,] Mask) detect_text_lines(byte[,] gray, int threshold = 180)
    {
        var mask = RemoveRulesAndNoise(gray, threshold);
        int h = mask.GetLength(0), w = mask.GetLength(1);
        var rowProjection = new int[h];
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) rowProjection[y] += mask[y, x];
        var runs = new List<DetectedLine>();
        int y0 = 0;
        while (y0 < h)
        {
            if (rowProjection[y0] == 0) { y0++; continue; }
            int start = y0;
            while (y0 + 1 < h && rowProjection[y0 + 1] > 0) y0++;
            int end = y0, inkCount = 0, maxRowInk = 0;
            for (int yy = start; yy <= end; yy++) { inkCount += rowProjection[yy]; maxRowInk = Math.Max(maxRowInk, rowProjection[yy]); }
            if (end - start + 1 >= 5 && inkCount >= 100 && maxRowInk >= 8)
            {
                int minX = w, maxX = -1, minY = end + 1, maxY = start - 1;
                for (int yy = start; yy <= end; yy++) for (int x = 0; x < w; x++) if (mask[yy, x] > 0)
                { minX = Math.Min(minX, x); maxX = Math.Max(maxX, x); minY = Math.Min(minY, yy); maxY = Math.Max(maxY, yy); }
                if (maxX >= minX)
                {
                    if (maxX - minX + 1 < 28) y0++;
                    else if (!(maxX - minX > w * .45 && end - start < 5))
                        runs.Add(new DetectedLine { X1 = minX, Y1 = minY, X2 = maxX, Y2 = maxY, InkPixels = inkCount });
                }
            }
            y0++;
        }
        var merged = new List<DetectedLine>();
        foreach (var line in runs)
        {
            if (merged.Count > 0 && line.Y1 - merged[^1].Y2 <= 2 && line.X1 <= merged[^1].X2 + 8)
            {
                var prev = merged[^1]; prev.X1 = Math.Min(prev.X1, line.X1); prev.X2 = Math.Max(prev.X2, line.X2);
                prev.Y2 = Math.Max(prev.Y2, line.Y2); prev.InkPixels += line.InkPixels;
            }
            else merged.Add(line);
        }
        return (merged, mask);
    }

    public static List<(int X1, int Y1, int X2, int Y2)> segment_line_units(byte[,] mask, DetectedLine line)
    {
        // IMPORTANT: do not remove horizontal morphology here. A Chinese 一 is itself
        // a horizontal stroke; deleting long horizontal components destroys glyph data.
        var roi = ImageUtils.Crop(mask, line.X1, line.Y1, line.X2, line.Y2);
        int rh = roi.GetLength(0), rw = roi.GetLength(1);
        var projection = new int[rw];
        for (int x = 0; x < rw; x++)
            for (int y = 0; y < rh; y++)
                if (roi[y, x] != 0) projection[x]++;

        var runs = new List<(int Start, int End)>();
        int x0 = 0;
        while (x0 < rw)
        {
            if (projection[x0] == 0) { x0++; continue; }
            int begin = x0;
            while (x0 + 1 < rw && projection[x0 + 1] > 0) x0++;
            runs.Add((begin, x0));
            x0++;
        }

        // Merge tiny vertical-projection gaps. This keeps broken strokes and many
        // touching/near-touching Chinese glyphs together without erasing any ink.
        var merged = new List<(int Start, int End)>();
        int mergeGap = Math.Max(0, (int)Math.Round(line.Height * .025));
        foreach (var run in runs)
        {
            if (merged.Count > 0 && run.Start - merged[^1].End - 1 <= mergeGap)
                merged[^1] = (merged[^1].Start, run.End);
            else merged.Add(run);
        }

        var boxes = new List<(int X1, int Y1, int X2, int Y2)>();
        foreach (var run in merged)
        {
            int minY = rh, maxY = -1, ink = 0;
            for (int y = 0; y < rh; y++)
                for (int x = run.Start; x <= run.End; x++)
                    if (roi[y, x] != 0)
                    {
                        minY = Math.Min(minY, y);
                        maxY = Math.Max(maxY, y);
                        ink++;
                    }
            if (maxY < minY || ink == 0) continue;
            boxes.Add((line.X1 + run.Start, line.Y1 + minY,
                       line.X1 + run.End, line.Y1 + maxY));
        }
        return boxes;
    }

    /// <summary>
    /// Estimates the local baseline along a scanned source row.
    /// Tall glyph bodies are anchors; short horizontal marks (一), commas and dots
    /// are deliberately excluded and inherit a baseline from nearby full glyphs.
    /// A local weighted line fit follows gradual page curl/rotation across the row.
    /// </summary>
    private static float[] estimate_local_baselines(
        IReadOnlyList<(int X1, int Y1, int X2, int Y2)> boxes, DetectedLine line)
    {
        var result = new float[boxes.Count];
        if (boxes.Count == 0) return result;

        var anchors = new List<(double X, double Y)>();
        double minAnchorHeight = Math.Max(3.0, line.Height * 0.48);
        double maxAnchorWidth = Math.Max(line.Height * 2.0, 8.0);

        for (int i = 0; i < boxes.Count; i++)
        {
            var b = boxes[i];
            int width = b.X2 - b.X1 + 1;
            int height = b.Y2 - b.Y1 + 1;
            // Reject thin horizontal strokes and small punctuation as baseline anchors.
            if (height >= minAnchorHeight && width <= maxAnchorWidth)
                anchors.Add(((b.X1 + b.X2) * 0.5, b.Y2));
        }

        if (anchors.Count == 0)
        {
            Array.Fill(result, line.Y2);
            return result;
        }

        for (int i = 0; i < boxes.Count; i++)
        {
            double x = (boxes[i].X1 + boxes[i].X2) * 0.5;
            var nearest = anchors
                .OrderBy(a => Math.Abs(a.X - x))
                .Take(Math.Min(7, anchors.Count))
                .OrderBy(a => a.X)
                .ToArray();

            // Median-filter local anchor heights so one descender/noisy component
            // cannot bend the estimated baseline sharply.
            var ys = nearest.Select(a => a.Y).Order().ToArray();
            double medianY = ys.Length % 2 == 1
                ? ys[ys.Length / 2]
                : (ys[ys.Length / 2 - 1] + ys[ys.Length / 2]) * 0.5;
            double outlierLimit = Math.Max(2.0, line.Height * 0.22);
            var filtered = nearest.Where(a => Math.Abs(a.Y - medianY) <= outlierLimit).ToArray();
            if (filtered.Length == 0) filtered = nearest;

            if (filtered.Length == 1)
            {
                result[i] = (float)filtered[0].Y;
                continue;
            }

            // Weighted least-squares local line: enough to follow page tilt and
            // gentle curl without letting distant parts of the row dominate.
            double sw = 0, sx = 0, sy = 0, sxx = 0, sxy = 0;
            foreach (var a in filtered)
            {
                double dx = a.X - x;
                double weight = 1.0 / (1.0 + Math.Abs(dx) / Math.Max(1.0, line.Height));
                sw += weight;
                sx += weight * dx;
                sy += weight * a.Y;
                sxx += weight * dx * dx;
                sxy += weight * dx * a.Y;
            }
            double denominator = sw * sxx - sx * sx;
            double estimate = Math.Abs(denominator) < 1e-8
                ? sy / Math.Max(sw, 1e-8)
                : (sy * sxx - sx * sxy) / denominator;
            result[i] = (float)Math.Clamp(estimate, line.Y1, line.Y2);
        }
        return result;
    }

    /// <summary>Robust local seam estimate from several full-height glyphs at one row edge.</summary>
    private sealed record SeamBaselineEstimate(float OffsetFromRowTop, int[] SelectedGlyphIndices, float[] SelectedBaselineOffsets, int TypicalGlyphHeight);

    private static SeamBaselineEstimate? estimate_seam_baseline(
        IReadOnlyList<(int X1, int Y1, int X2, int Y2)> boxes,
        IReadOnlyList<float> localBaselines, DetectedLine line, bool fromEnd, int maxGlyphs = 5)
    {
        if (boxes.Count == 0 || boxes.Count != localBaselines.Count) return null;
        var heights = boxes.Select(b => b.Y2 - b.Y1 + 1).Where(h => h >= 2).Order().ToArray();
        if (heights.Length == 0) return null;
        int typicalHeight = heights[heights.Length / 2];
        // Short punctuation, 一 and em-dashes are not reliable baseline anchors.
        int minHeight = Math.Max(3, (int)Math.Ceiling(typicalHeight * 0.62));
        int maxHeight = Math.Max(minHeight, (int)Math.Ceiling(typicalHeight * 1.45));
        var candidates = Enumerable.Range(0, boxes.Count).Where(i =>
        {
            var b = boxes[i]; int h = b.Y2 - b.Y1 + 1; int w = b.X2 - b.X1 + 1;
            return h >= minHeight && h <= maxHeight && w <= Math.Max(typicalHeight * 1.55, 8);
        }).ToList();
        if (fromEnd) candidates.Reverse();
        var selected = candidates.Take(maxGlyphs).ToArray();
        if (selected.Length == 0) return null;
        var offsets = selected.Select(i => localBaselines[i] - line.Y1).Order().ToArray();
        float median = offsets.Length % 2 == 1 ? offsets[offsets.Length / 2] :
            (offsets[offsets.Length / 2 - 1] + offsets[offsets.Length / 2]) * 0.5f;
        return new SeamBaselineEstimate(median, selected, selected.Select(i => localBaselines[i] - line.Y1).ToArray(), typicalHeight);
    }

    private sealed class GlyphCrop
    {
        public required byte[,] Image { get; init; }
        public required (int X1, int Y1, int X2, int Y2) InkBox { get; init; }
        public required (int X1, int Y1, int X2, int Y2) CropBox { get; init; }
        public required float LocalBaseline { get; init; }
        public required float TopOffset { get; init; }
        public required TextRunKind Kind { get; init; }
    }

    private sealed record BuiltToken(LayoutUnit Unit, int FirstGlyph, int LastGlyph, int SourceGap, string Reason);

    private static double MedianPositive(IEnumerable<int> values)
    {
        var a = values.Where(v => v > 0).Order().ToArray();
        if (a.Length == 0) return 0;
        int m = a.Length / 2;
        return a.Length % 2 == 1 ? a[m] : (a[m - 1] + a[m]) * .5;
    }

    /// <summary>
    /// Builds the actual reflow units. Latin letters are grouped into indivisible
    /// words; CJK glyphs remain individually wrappable; punctuation is attached
    /// to its preceding token. Word boundaries are measured from the original ink
    /// boxes, never from padded grayscale crop rectangles.
    /// </summary>
    private static List<BuiltToken> BuildWordTokens(
        IReadOnlyList<GlyphCrop> glyphs,
        TextLayoutAnalysis analysis,
        int sourceLine,
        int sourceRowHeight,
        double scale,
        int lineJoinGap,
        double medianGlyphHeight)
    {
        var output = new List<BuiltToken>();
        if (glyphs.Count == 0) return output;

        var rawGaps = new int[Math.Max(0, glyphs.Count - 1)];
        for (int i = 1; i < glyphs.Count; i++)
            rawGaps[i - 1] = Math.Max(0, glyphs[i].InkBox.X1 - glyphs[i - 1].InkBox.X2 - 1);
        double medianGap = MedianPositive(rawGaps);
        double wordThreshold = Math.Max(medianGlyphHeight * .22, medianGap * 1.75);

        bool IsPunctuation(TextRunKind k) => k == TextRunKind.Punctuation;
        bool IsLatin(TextRunKind k) => k is TextRunKind.Latin or TextRunKind.NumericOrLatin;
        bool IsCjk(TextRunKind k) => k == TextRunKind.Cjk;

        bool IsWordBoundary(int leftIndex, int rightIndex)
        {
            int gap = rawGaps[leftIndex];
            var left = glyphs[leftIndex].Kind;
            var right = glyphs[rightIndex].Kind;
            // Punctuation on the right belongs to the preceding token. When it is
            // on the left, look through it to the preceding text glyph so a normal
            // space after "word," can still terminate that word.
            if (IsPunctuation(right)) return false;
            var semanticLeft = IsPunctuation(left) && leftIndex > 0
                ? glyphs[leftIndex - 1].Kind : left;
            if (IsPunctuation(left) && leftIndex == 0) return false;
            if (IsCjk(semanticLeft) && IsCjk(right)) return true; // CJK: one glyph per wrapping unit.

            bool localLatin = IsLatin(semanticLeft) || IsLatin(right);
            bool rowLatinEvidence = analysis.LatinScore >= .46 && analysis.CjkScore < .78;
            bool explicitWord = leftIndex < analysis.Gaps.Count &&
                                analysis.Gaps[leftIndex].Kind == GapKind.Word;
            bool geometricWord = (localLatin || rowLatinEvidence) && gap >= wordThreshold &&
                                 gap >= medianGlyphHeight * .22;
            if ((explicitWord && (localLatin || rowLatinEvidence)) || geometricWord) return true;

            // A script transition is a token boundary even when the source has no
            // whitespace (e.g. "GDP增长"). It does not invent a space.
            if ((IsLatin(semanticLeft) && IsCjk(right)) || (IsCjk(semanticLeft) && IsLatin(right))) return true;
            // Unknown geometry must remain safely wrappable at glyph boundaries;
            // only a row with positive Latin evidence is allowed to accumulate
            // unknown glyphs into an atomic word token.
            if (!localLatin && !rowLatinEvidence) return true;
            return false;
        }

        var groups = new List<(int Start, int End, string Kind, int Gap, string Reason)>();
        int start = 0;
        int pendingGap = 0;
        string pendingReason = "line_start";
        for (int i = 1; i < glyphs.Count; i++)
        {
            bool split = IsWordBoundary(i - 1, i);
            if (!split) continue;

            var leftKind = glyphs[i - 1].Kind;
            var rightKind = glyphs[i].Kind;
            var semanticLeftKind = IsPunctuation(leftKind) && i > 1
                ? glyphs[i - 2].Kind : leftKind;
            bool latinWord = (IsLatin(semanticLeftKind) || IsLatin(leftKind)) &&
                             (IsLatin(rightKind) || (analysis.LatinScore >= .46 && analysis.CjkScore < .78));
            int gap = rawGaps[i - 1];
            bool rowLatinEvidence = analysis.LatinScore >= .46 && analysis.CjkScore < .78;
            string reason = ((IsLatin(semanticLeftKind) || IsLatin(leftKind) || IsLatin(rightKind) || rowLatinEvidence) &&
                             rawGaps[i - 1] >= medianGlyphHeight * .18)
                ? "latin_word_boundary"
                : (IsCjk(leftKind) && IsCjk(rightKind) ? "cjk_glyph_boundary" : "script_transition");
            string groupKind = Enumerable.Range(start, i - start).Any(j => IsLatin(glyphs[j].Kind))
                ? "latin_word"
                : Enumerable.Range(start, i - start).All(j => IsCjk(glyphs[j].Kind) || IsPunctuation(glyphs[j].Kind))
                    ? "cjk_glyphs" : "mixed_or_unknown";
            groups.Add((start, i - 1, groupKind, pendingGap, pendingReason));
            start = i;
            pendingGap = latinWord
                ? Math.Max(gap, (int)Math.Round(medianGlyphHeight * .22))
                : gap;
            pendingReason = reason;
        }
        string finalKind = Enumerable.Range(start, glyphs.Count - start).Any(j => IsLatin(glyphs[j].Kind))
            ? "latin_word"
            : Enumerable.Range(start, glyphs.Count - start).All(j => IsCjk(glyphs[j].Kind) || IsPunctuation(glyphs[j].Kind))
                ? "cjk_glyphs" : "mixed_or_unknown";
        groups.Add((start, glyphs.Count - 1, finalKind, pendingGap, pendingReason));

        // Attach punctuation-only groups to the preceding token. This prevents a
        // comma/period from starting a visual line by itself.
        for (int i = groups.Count - 1; i > 0; i--)
        {
            var g = groups[i];
            bool punctuationOnly = Enumerable.Range(g.Start, g.End - g.Start + 1)
                .All(j => IsPunctuation(glyphs[j].Kind));
            if (!punctuationOnly) continue;
            var prev = groups[i - 1];
            groups[i - 1] = (prev.Start, g.End, prev.Kind, prev.Gap, prev.Reason);
            groups.RemoveAt(i);
        }

        foreach (var group in groups)
        {
            int minY = Enumerable.Range(group.Start, group.End - group.Start + 1)
                .Min(i => glyphs[i].CropBox.Y1);
            int maxY = Enumerable.Range(group.Start, group.End - group.Start + 1)
                .Max(i => glyphs[i].CropBox.Y2);
            int totalWidth = 0;
            for (int i = group.Start; i <= group.End; i++)
            {
                if (i > group.Start)
                {
                    var prev = glyphs[i - 1].CropBox;
                    var cur = glyphs[i].CropBox;
                    totalWidth += Math.Max(0, cur.X1 - prev.X2 - 1);
                }
                totalWidth += glyphs[i].Image.GetLength(1);
            }
            int tokenHeight = maxY - minY + 1;
            var tokenImage = new byte[tokenHeight, Math.Max(1, totalWidth)];
            for (int y = 0; y < tokenHeight; y++)
                for (int x = 0; x < totalWidth; x++) tokenImage[y, x] = 255;

            int cursorX = 0;
            int unionX1 = int.MaxValue, unionX2 = int.MinValue;
            int unionY1 = int.MaxValue, unionY2 = int.MinValue;
            for (int i = group.Start; i <= group.End; i++)
            {
                var g = glyphs[i];
                if (i > group.Start)
                    cursorX += Math.Max(0, g.CropBox.X1 - glyphs[i - 1].CropBox.X2 - 1);
                ImageUtils.Paste(tokenImage, g.Image, cursorX, g.CropBox.Y1 - minY);
                cursorX += g.Image.GetLength(1);
                unionX1 = Math.Min(unionX1, g.CropBox.X1);
                unionX2 = Math.Max(unionX2, g.CropBox.X2);
                unionY1 = Math.Min(unionY1, g.CropBox.Y1);
                unionY2 = Math.Max(unionY2, g.CropBox.Y2);
            }

            int gapBefore = group.Start == 0
                ? Math.Max(0, lineJoinGap)
                : (int)Math.Round(group.Gap * scale);
            // Preserve a minimum visible word separator after scaling. This avoids
            // a source word gap becoming visually indistinguishable at small sizes.
            if (group.Reason == "latin_word_boundary")
                gapBefore = Math.Max(gapBefore, (int)Math.Round(medianGlyphHeight * scale * .20));

            float topOffset = (float)(glyphs.Skip(group.Start).Take(group.End - group.Start + 1)
                .Min(g => g.TopOffset) * scale);
            float baseline = glyphs[group.Start].LocalBaseline;
            var unit = new LayoutUnit(
                ImageUtils.Resize(tokenImage, Math.Max(1, (int)Math.Round(tokenImage.GetLength(1) * scale)),
                    Math.Max(1, (int)Math.Round(tokenImage.GetLength(0) * scale)), cubic: scale >= 1),
                gapBefore, sourceLine, (unionX1, unionY1, unionX2, unionY2),
                baseline - unionY2, sourceRowHeight, baseline, topOffset,
                group.Kind, group.End - group.Start + 1);
            output.Add(new BuiltToken(unit, group.Start, group.End, group.Gap, group.Reason));
        }
        return output;
    }

    private static (List<byte[,]> Pages, List<Placement> Placements) paginate_units(
        IReadOnlyList<object> units, int outputWidth, int outputHeight, int margin,
        int rowAdvance, int rowContentHeight, int paragraphGap)
    {
        int contentWidth = outputWidth - margin * 2;
        var pages = new List<byte[,]>();
        var placements = new List<Placement>();
        byte[,] page = NewWhitePage(outputHeight, outputWidth);
        int x = margin, rowTop = margin, pageIndex = 0;
        int pendingIndent = 0;
        bool hasContentOnRow = false;
        bool pageHasContent = false;

        void NewPage()
        {
            if (pageHasContent) pages.Add(page);
            pageIndex++;
            page = NewWhitePage(outputHeight, outputWidth);
            x = margin + pendingIndent;
            rowTop = margin;
            hasContentOnRow = false;
            pageHasContent = false;
        }

        void NextLine(int extraGap = 0)
        {
            if (hasContentOnRow)
            {
                rowTop += rowAdvance + Math.Max(0, extraGap);
                x = margin + pendingIndent;
                hasContentOnRow = false;
            }
            else if (extraGap > 0 && x == margin + pendingIndent)
                rowTop += extraGap;
            if (rowTop + rowAdvance > outputHeight - margin)
                NewPage();
        }

        foreach (var entry in units)
        {
            if (entry is ParagraphBreak marker)
            {
                NextLine(marker.ExtraGap);
                pendingIndent = Math.Clamp(marker.Indent, 0, Math.Max(0, contentWidth / 3));
                x = margin + pendingIndent;
                continue;
            }

            var item = (LayoutUnit)entry;
            byte[,] glyph = item.Image;
            int gw = glyph.GetLength(1), gh = glyph.GetLength(0);
            // TopOffset was already multiplied by the page-wide reflow scale when
            // the unit was created. This local factor is only an emergency shrink
            // when a single glyph is wider than the output content area.
            double glyphScale = 1.0;
            if (gw > contentWidth)
            {
                glyphScale = (double)contentWidth / gw;
                glyph = ImageUtils.Resize(glyph, contentWidth, Math.Max(1, (int)Math.Round(gh * glyphScale)), false);
                gw = glyph.GetLength(1); gh = glyph.GetLength(0);
            }
            int gap = Math.Max(0, item.GapBefore);
            if (hasContentOnRow && x + gap + gw > outputWidth - margin)
            {
                NextLine();
                gap = 0;
            }
            if (!hasContentOnRow && x + gw > outputWidth - margin)
            {
                pendingIndent = 0;
                x = margin;
            }

            // Position by the original glyph top within its source row. This is
            // deliberately not the glyph crop's bottom: short horizontal glyphs
            // such as 一 and em-dashes must retain their actual vertical location.
            // TopOffset is already page-scaled; only apply an emergency glyph shrink.
            int glyphY = rowTop + (int)Math.Round(item.TopOffset * glyphScale);
            if (glyphY < 0) glyphY = 0;
            if (glyphY + gh > outputHeight - margin)
            {
                NewPage();
                glyphY = rowTop + (int)Math.Round(item.TopOffset * glyphScale);
            }
            x += gap;
            ImageUtils.Paste(page, glyph, x, glyphY);
            placements.Add(new Placement
            {
                Unit = placements.Count, Page = pageIndex, X = x, Y = glyphY,
                Width = gw, Height = gh, GapBefore = gap,
                TokenKind = item.TokenKind, GlyphCount = item.GlyphCount
            });
            x += gw;
            hasContentOnRow = true;
            pageHasContent = true;
            // Paragraph indentation applies only to the first visual output line;
            // wrapped continuation lines return to the body margin.
            pendingIndent = 0;
        }

        if (pageHasContent || pages.Count == 0) pages.Add(page);
        return (pages, placements);
    }

    private static byte[,] NewWhitePage(int height, int width)
    {
        var page = new byte[height, width];
        for (int y = 0; y < height; y++) for (int x = 0; x < width; x++) page[y, x] = 255;
        return page;
    }

    public static ReflowReport Run(string inputPath, string outputDir, int outputWidth = 1200,
        int outputHeight = 1600, int margin = 64, int targetXHeight = 30, int threshold = 180, int dpi = 200)
        => RunCore(ImageUtils.LoadGray(inputPath), inputPath, outputDir, outputWidth, outputHeight, margin, targetXHeight, threshold, dpi);

    /// <summary>Direct bitmap overload for PDFium/SkiaSharp callers; no temporary image file is required.</summary>
    public static ReflowReport Run(SKBitmap source, string outputDir, int outputWidth = 1200,
        int outputHeight = 1600, int margin = 64, int targetXHeight = 30, int threshold = 180, int dpi = 200)
        => RunCore(ImageUtils.ToGray(source), "<SKBitmap>", outputDir, outputWidth, outputHeight, margin, targetXHeight, threshold, dpi);

    public static ReflowReport Run(byte[,] gray, string outputDir, int outputWidth = 1200,
        int outputHeight = 1600, int margin = 64, int targetXHeight = 30, int threshold = 180, int dpi = 200)
        => RunCore(gray, "<gray-buffer>", outputDir, outputWidth, outputHeight, margin, targetXHeight, threshold, dpi);

    private static ReflowReport RunCore(byte[,] gray, string inputPath, string outputDir, int outputWidth,
        int outputHeight, int margin, int targetXHeight, int threshold, int dpi)
    {
        if (outputWidth <= margin * 2 || outputHeight <= margin * 2) throw new ArgumentOutOfRangeException(nameof(outputWidth), "Output dimensions must exceed twice the margin.");
        Directory.CreateDirectory(outputDir);
        var (lines, mask) = detect_text_lines(gray, threshold);
        if (lines.Count == 0) throw new InvalidOperationException("No text lines detected; inspect 02_clean_text_mask.png and threshold settings.");
        var rows = lines.Select(l => new TextRow(l.X1, l.Y1, l.X2, l.Y2)).ToList();
        var multilineResult = multiline.multiline_params_calculate(gray, rows, threshold);
        ImageUtils.SaveMask(mask, Path.Combine(outputDir, "02_clean_text_mask.png"));
        ImageUtils.SaveOverlay(gray, lines.Select(l => (l.X1, l.Y1, l.X2, l.Y2)).ToList(), Path.Combine(outputDir, "03_detected_lines.png"));

        double medianHeight = Median(lines.Select(l => (double)l.Height));
        double scale = Math.Min(3.0, targetXHeight / Math.Max(1.0, medianHeight * .82));
        var units = new List<object>();
        var unitDebug = new List<object>();
        var lineUnitCounts = new List<int>();
        var allSegmentBoxes = new List<(int X1, int Y1, int X2, int Y2)>();
        var allTokenBoxes = new List<(int X1, int Y1, int X2, int Y2)>();
        var sourceGaps = new List<int>();
        for (int i = 0; i < lines.Count - 1; i++)
            sourceGaps.Add(Math.Max(0, lines[i + 1].Y1 - lines[i].Y2 - 1));
        var normalGaps = sourceGaps.Where(g => g <= Math.Max(8, medianHeight * 1.2)).Select(g => (double)g).ToArray();
        double medianSourceGap = normalGaps.Length > 0 ? Median(normalGaps) : medianHeight * .35;
        int paragraphGap = Math.Max(2, (int)Math.Round(Math.Max(medianSourceGap * scale, medianHeight * scale * .45)));
        // The output row has a stable height. Every glyph is positioned by its
        // offset from the bottom of its original source row, not by a guessed baseline.
        int rowContentHeight = Math.Max(1, (int)Math.Round(medianHeight * scale));
        int minimumRowAdvance = rowContentHeight;
        int rowAdvance = Math.Max(minimumRowAdvance, Math.Max(1, (int)Math.Round(
            multilineResult.MedianRowPitch > 0 ? multilineResult.MedianRowPitch * scale : medianHeight * scale * 1.25)));
        double bodyLeft = multilineResult.Lines.Count > 0
            ? Median(multilineResult.Lines.Where(m => !m.Centered).Select(m => (double)m.Left))
            : lines.Min(l => l.X1);

        // Seam reference from several full-height glyphs at the previous row END.
        // The literal final glyph is not trusted because it may be punctuation or 一.
        SeamBaselineEstimate? previousTailSeam = null;
        var textLayoutAnalyses = new List<TextLayoutAnalysis>();
        TextLayoutAnalysis? previousTextLayout = null;
        bool previousLineEndsWithHyphenLikeMark = false;

        for (int li = 0; li < lines.Count; li++)
        {
            var line = lines[li];
            var metrics = li < multilineResult.Lines.Count ? multilineResult.Lines[li] : null;
            int sourceGap = li > 0 ? sourceGaps[li - 1] : 0;
            bool largeGap = li > 0 && sourceGap > Math.Max(medianHeight * 1.15, medianSourceGap * 2.5);
            bool startsParagraph = (li == 0 && (metrics?.Indented ?? false)) ||
                (li > 0 && (largeGap || (metrics?.Indented ?? false) || (metrics?.Centered ?? false)));
            if (startsParagraph)
            {
                previousTailSeam = null;
                int indent = metrics?.Indented == true
                    ? (int)Math.Round(Math.Max(0, metrics.Left - bodyLeft) * scale) : 0;
                units.Add(new ParagraphBreak { ExtraGap = li == 0 ? 0 : paragraphGap, Indent = indent,
                    Reason = largeGap ? "large_vertical_gap" : metrics?.Centered == true ? "centered_block" : "first_line_indent" });
                unitDebug.Add(new { paragraph_break_before_line = li, source_gap = sourceGap,
                    indented = metrics?.Indented ?? false, centered = metrics?.Centered ?? false,
                    reason = largeGap ? "large_vertical_gap" : metrics?.Centered == true ? "centered_block" : "first_line_indent" });
            }

            var boxes = segment_line_units(mask, line);
            lineUnitCounts.Add(boxes.Count);
            allSegmentBoxes.AddRange(boxes);
            // Estimate a separate baseline for each glyph position. This follows
            // scanned-page tilt/curl and prevents thin 一 strokes or punctuation
            // from defining the baseline for the whole row.
            var localBaselines = estimate_local_baselines(boxes, line);
            var textLayout = TextLayoutAnalyzer.Analyze(boxes, localBaselines, line.Height);
            textLayoutAnalyses.Add(textLayout);
            int lineJoinGap = li > 0 && !startsParagraph && previousTextLayout is not null
                ? TextLayoutAnalyzer.GetLineJoinGap(previousTextLayout, textLayout,
                    previousLineEndsWithHyphenLikeMark, scale)
                : 0;
            float seamShift = 0f;
            var currentHeadSeam = estimate_seam_baseline(boxes, localBaselines, line, fromEnd: false, maxGlyphs: 5);
            if (!startsParagraph && previousTailSeam is not null && currentHeadSeam is not null)
            {
                // Match a group of full-height characters at the previous row END
                // against a group at the current row START. This is character-local,
                // not a comparison of whole-row baselines. Short punctuation and
                // horizontal strokes are excluded by the height filter above.
                seamShift = previousTailSeam.OffsetFromRowTop - currentHeadSeam.OffsetFromRowTop;
            }
            // Expand grayscale crops for antialias preservation, but keep all gap
            // measurements based on the unpadded ink boxes. Padding is only a raster
            // safety border and must never consume a semantic word separator.
            const int glyphPadding = 2;
            var paddedBoxes = boxes.Select(b => ImageUtils.ExpandBox(
                b, gray.GetLength(1), gray.GetLength(0), glyphPadding)).ToList();
            // Prevent duplicated pixels when safety borders overlap.
            for (int bi = 1; bi < paddedBoxes.Count; bi++)
            {
                var left = paddedBoxes[bi - 1];
                var right = paddedBoxes[bi];
                if (left.X2 >= right.X1)
                {
                    int split = (boxes[bi - 1].X2 + boxes[bi].X1) / 2;
                    paddedBoxes[bi - 1] = (left.X1, left.Y1, split, left.Y2);
                    paddedBoxes[bi] = (split + 1, right.Y1, right.X2, right.Y2);
                }
            }

            var glyphCrops = new List<GlyphCrop>(boxes.Count);
            double medianGlyphHeight = Median(boxes.Select(b => (double)(b.Y2 - b.Y1 + 1)));
            for (int bi = 0; bi < boxes.Count; bi++)
            {
                var inkBox = boxes[bi];
                var cropBox = paddedBoxes[bi];
                var crop = ImageUtils.Crop(gray, cropBox.X1, cropBox.Y1, cropBox.X2, cropBox.Y2);
                TextRunKind kind = TextRunKind.Unknown;
                // The run list contains ranges, not a per-glyph array. Resolve the
                // local type from the matching run; punctuation remains attachable.
                foreach (var run in textLayout.Runs)
                    if (bi >= run.StartGlyphIndex && bi <= run.EndGlyphIndex)
                    { kind = run.Kind; break; }
                float sourceTopOffset = cropBox.Y1 - line.Y1 + seamShift;
                glyphCrops.Add(new GlyphCrop
                {
                    Image = crop,
                    InkBox = inkBox,
                    CropBox = cropBox,
                    LocalBaseline = localBaselines[bi],
                    TopOffset = sourceTopOffset,
                    Kind = kind
                });
            }

            var builtTokens = BuildWordTokens(glyphCrops, textLayout, li, line.Height,
                scale, lineJoinGap, medianGlyphHeight);
            foreach (var built in builtTokens)
            {
                units.Add(built.Unit);
                if (built.Unit.SourceBox is { } tokenBox) allTokenBoxes.Add(tokenBox);
                unitDebug.Add(new
                {
                    source_line = li,
                    token_kind = built.Unit.TokenKind,
                    glyph_count = built.Unit.GlyphCount,
                    first_glyph_index = built.FirstGlyph,
                    last_glyph_index = built.LastGlyph,
                    source_union_box = built.Unit.SourceBox is { } ub
                        ? new[] { ub.X1, ub.Y1, ub.X2, ub.Y2 } : null,
                    source_gap_before = built.SourceGap,
                    gap_class = built.Reason,
                    line_layout_type = textLayout.Type.ToString(),
                    line_latin_score = textLayout.LatinScore,
                    line_cjk_score = textLayout.CjkScore,
                    line_join_gap_scaled = lineJoinGap,
                    scaled_size = new[] { built.Unit.Width, built.Unit.Height },
                    token_text = (string?)null // no OCR: geometry never fabricates Unicode text
                });
            }

            // Save a robust baseline reference from the last several full-height
            // glyphs of this row for matching against the next row's first group.
            var currentTailSeam = estimate_seam_baseline(boxes, localBaselines, line, fromEnd: true, maxGlyphs: 5);
            previousTailSeam = currentTailSeam is null ? null : currentTailSeam with
            {
                OffsetFromRowTop = currentTailSeam.OffsetFromRowTop + seamShift
            };
            previousTextLayout = textLayout;
            previousLineEndsWithHyphenLikeMark = textLayout.HasTrailingHyphenLikeMark;

            // A short final line ends the paragraph. Centered headings are isolated
            // both before and after so they cannot flow into body text.
            bool nextStartsParagraph = false;
            if (li + 1 < lines.Count)
            {
                var nextMetrics = li + 1 < multilineResult.Lines.Count ? multilineResult.Lines[li + 1] : null;
                int nextGap = sourceGaps[li];
                nextStartsParagraph = nextGap > Math.Max(medianHeight * 1.15, medianSourceGap * 2.5)
                    || (nextMetrics?.Indented ?? false) || (nextMetrics?.Centered ?? false);
            }
            if (li + 1 < lines.Count && !nextStartsParagraph &&
                (metrics?.Centered == true || metrics?.ShortLine == true))
            {
                units.Add(new ParagraphBreak { ExtraGap = paragraphGap, Indent = 0,
                    Reason = metrics?.Centered == true ? "centered_line_end" : "short_line_end" });
                // The next source line starts a new paragraph, so it must not inherit
                // the previous paragraph's seam baseline correction.
                previousTailSeam = null;
                previousTextLayout = null;
                previousLineEndsWithHyphenLikeMark = false;
            }
        }
        ImageUtils.SaveSegmentOverlay(gray, allSegmentBoxes,
            Path.Combine(outputDir, "04_segmented_units.png"));
        ImageUtils.SaveSegmentOverlay(gray, allTokenBoxes,
            Path.Combine(outputDir, "04_word_tokens.png"));
        if (!units.Any(u => u is LayoutUnit)) throw new InvalidOperationException("Rows were detected but no glyph units could be segmented.");
        int outputLineGap = Math.Max(2, rowAdvance - (int)Math.Round(medianHeight * scale));
        var (pages, placements) = paginate_units(units, outputWidth, outputHeight, margin,
            rowAdvance, rowContentHeight, paragraphGap);
        var pagePaths = new List<string>();
        for (int i = 0; i < pages.Count; i++)
        {
            string path = Path.Combine(outputDir, $"04_reflowed_page_{i + 1:000}.png");
            ImageUtils.SaveGray(pages[i], path); pagePaths.Add(path);
        }
        if (pages.Count > 0) ImageUtils.SaveGray(pages[0], Path.Combine(outputDir, "04_reflowed_page.png"));
        var report = new ReflowReport
        {
            Input = inputPath, InputSize = [gray.GetLength(1), gray.GetLength(0)], Output = pagePaths[0], OutputPages = pagePaths,
            OutputSize = [outputWidth, outputHeight], DetectedLineCount = lines.Count,
            SegmentedUnitCount = units.Count(u => u is LayoutUnit),
            SourceGlyphCount = lineUnitCounts.Sum(),
            WordTokenCount = units.OfType<LayoutUnit>().Count(u => u.TokenKind == "latin_word"),
            ParagraphBreakCount = units.Count(u => u is ParagraphBreak),
            UnitsPerSourceLine = lineUnitCounts, SourceLineBoxes = lines, MedianSourceLineHeight = medianHeight,
            EffectiveScale = scale, TargetXHeight = targetXHeight, OutputLineGap = outputLineGap,
            PageCount = pages.Count, Placements = placements, Units = unitDebug, MultilineAnalysis = multilineResult,
            TextLayoutAnalyses = textLayoutAnalyses,
            Method = "horizontal-projection glyph bands; local geometry-only script runs; word-token construction from unpadded ink gaps; Latin words are atomic wrapping units; CJK glyphs remain independently wrappable; punctuation attaches to preceding token; padded grayscale crops; preserve source glyph-top offsets; character-group seam baseline matching (last/first up to five full-height glyphs; punctuation and thin strokes excluded); cubic enlargement; indentation/short-line paragraph flushing; no OCR",
            FidelityNote = "Added geometry-only layout classification as a supplemental heuristic; upstream k2pdfopt does not classify CJK/Latin and instead detects word gaps relative to TEXTROW.lcheight. This implementation estimates local CJK/Latin/Punctuation runs from glyph-box geometry, constructs atomic Latin word tokens using unpadded ink-box gaps, and preserves word boundaries during wrapping. It is not OCR and can misclassify short or mixed lines. Upstream exact textwords_add_word_gaps logic, hyphenation, WRAPBMP internals, column recursion and source mapping remain approximations or unimplemented."
        };
        File.WriteAllText(Path.Combine(outputDir, "05_reflow_report.json"), JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
        return report;
    }

    private static double Median(IEnumerable<double> values)
    {
        var a = values.Order().ToArray(); if (a.Length == 0) return 0;
        int m = a.Length / 2; return a.Length % 2 == 1 ? a[m] : (a[m - 1] + a[m]) / 2.0;
    }
    private static double Percentile(IEnumerable<double> values, double p)
    {
        var a = values.Order().ToArray(); if (a.Length == 0) return 0;
        double index = (a.Length - 1) * p / 100.0; int lo = (int)Math.Floor(index), hi = (int)Math.Ceiling(index);
        return a[lo] + (a[hi] - a[lo]) * (index - lo);
    }
}
