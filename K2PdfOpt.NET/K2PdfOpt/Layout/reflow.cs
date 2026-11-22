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
    public int Width => Image.GetLength(1);
    public int Height => Image.GetLength(0);
    public LayoutUnit(byte[,] image, int gapBefore = 0, int sourceLine = -1,
        (int X1, int Y1, int X2, int Y2)? sourceBox = null)
        => (Image, GapBefore, SourceLine, SourceBox) = (image, gapBefore, sourceLine, sourceBox);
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

    [Obsolete("Use segment_line_units")]
    public static List<(int X1, int Y1, int X2, int Y2)> _segment_line_units(byte[,] mask, DetectedLine line)
    {
        var roi = ImageUtils.Crop(mask, line.X1, line.Y1, line.X2, line.Y2);
        int rh = roi.GetLength(0), rw = roi.GetLength(1);
        var longHorizontal = BinaryImageUtils.Opening(roi, Math.Max(12, (int)(line.Height * 1.2)), 1);
        for (int y = 0; y < rh; y++) for (int x = 0; x < rw; x++) if (longHorizontal[y, x] > 0) roi[y, x] = 0;
        var cc = BinaryImageUtils.ConnectedComponents(roi);
        foreach (var c in cc.Components)
            if (c.Width > Math.Max(12, (int)(line.Height * 2.2)) && c.Height <= Math.Max(2, (int)(line.Height * .14)))
                for (int y = c.Y; y < c.Y + c.Height; y++) for (int x = c.X; x < c.X + c.Width; x++)
                    if (cc.Labels[y, x] == c.Label) roi[y, x] = 0;

        var projection = new int[rw];
        for (int x = 0; x < rw; x++) for (int y = 0; y < rh; y++) projection[x] += roi[y, x];
        var runs = new List<(int Start, int End)>();
        int x0 = 0;
        while (x0 < rw)
        {
            if (projection[x0] == 0) { x0++; continue; }
            int start = x0;
            while (x0 + 1 < rw && projection[x0 + 1] > 0) x0++;
            runs.Add((start, x0)); x0++;
        }
        var merged = new List<(int Start, int End)>();
        int mergeGap = Math.Max(1, (int)Math.Round(line.Height * .055));
        foreach (var run in runs)
        {
            if (merged.Count > 0 && run.Start - merged[^1].End - 1 <= mergeGap)
                merged[^1] = (merged[^1].Start, run.End);
            else merged.Add(run);
        }
        var units = new List<(int, int, int, int)>();
        foreach (var run in merged)
        {
            int minY = rh, maxY = -1, ink = 0;
            for (int y = 0; y < rh; y++) for (int x = run.Start; x <= run.End; x++)
                if (roi[y, x] > 0) { minY = Math.Min(minY, y); maxY = Math.Max(maxY, y); ink++; }
            if (maxY < minY || ink < 2) continue;
            units.Add((line.X1 + run.Start, line.Y1 + minY, line.X1 + run.End, line.Y1 + maxY));
        }
        return units;
    }

    // _segment_line_units处理结果中，“一”字可能忽略和位置错误
    public static List<(int X1, int Y1, int X2, int Y2)> segment_line_units(
    byte[,] mask,
    DetectedLine line)
    {
        // 保留原始文字行二值图。
        // 不再通过形态学开运算删除长横线，
        // 否则汉字“一”及其他横笔画会被删除。
        var roi = ImageUtils.Crop(
            mask,
            line.X1,
            line.Y1,
            line.X2,
            line.Y2);

        int rh = roi.GetLength(0);
        int rw = roi.GetLength(1);

        // 垂直投影：统计每一列的前景像素数量。
        var projection = new int[rw];

        for (int x = 0; x < rw; x++)
        {
            for (int y = 0; y < rh; y++)
            {
                if (roi[y, x] > 0)
                    projection[x]++;
            }
        }

        // 找出连续的非空列。
        var runs = new List<(int Start, int End)>();

        int x0 = 0;

        while (x0 < rw)
        {
            if (projection[x0] == 0)
            {
                x0++;
                continue;
            }

            int start = x0;

            while (x0 + 1 < rw &&
                   projection[x0 + 1] > 0)
            {
                x0++;
            }

            runs.Add((start, x0));
            x0++;
        }

        // 合并很小的空隙。
        // 汉字内部可能存在断开的笔画，
        // 不应把它们轻易拆成多个独立单元。
        var merged = new List<(int Start, int End)>();

        int mergeGap = Math.Max(
            1,
            (int)Math.Round(line.Height * 0.08));

        foreach (var run in runs)
        {
            if (merged.Count > 0 &&
                run.Start - merged[^1].End - 1 <= mergeGap)
            {
                merged[^1] = (
                    merged[^1].Start,
                    run.End);
            }
            else
            {
                merged.Add(run);
            }
        }

        var units =
            new List<(int X1, int Y1, int X2, int Y2)>();

        foreach (var run in merged)
        {
            int minY = rh;
            int maxY = -1;
            int ink = 0;

            for (int y = 0; y < rh; y++)
            {
                for (int x = run.Start; x <= run.End; x++)
                {
                    if (roi[y, x] == 0)
                        continue;

                    minY = Math.Min(minY, y);
                    maxY = Math.Max(maxY, y);
                    ink++;
                }
            }

            // 不再丢弃只有一个前景像素的区域。
            if (maxY < minY || ink < 1)
                continue;

            units.Add((
                line.X1 + run.Start,
                line.Y1 + minY,
                line.X1 + run.End,
                line.Y1 + maxY));
        }

        return units;
    }

    private static (List<byte[,]> Pages, List<Placement> Placements) paginate_units(
        IReadOnlyList<object> units, int outputWidth, int outputHeight, int margin, int lineGap, int paragraphGap)
    {
        int contentWidth = outputWidth - margin * 2;
        var pages = new List<byte[,]>(); var placements = new List<Placement>();
        byte[,] page = NewWhitePage(outputHeight, outputWidth);
        int x = margin, y = margin, currentLineHeight = 0, pageIndex = 0;
        void NewPage()
        {
            pages.Add(page); pageIndex++; page = NewWhitePage(outputHeight, outputWidth);
            x = margin; y = margin; currentLineHeight = 0;
        }
        void NextLine(int extraGap = 0)
        {
            if (x > margin) { y += currentLineHeight + lineGap + extraGap; x = margin; currentLineHeight = 0; }
        }
        for (int index = 0; index < units.Count; index++)
        {
            if (units[index] is string marker)
            {
                if (marker == "paragraph") NextLine(Math.Max(0, paragraphGap - lineGap));
                else if (marker == "line") NextLine();
                continue;
            }
            var item = (LayoutUnit)units[index];
            var unit = item.Image;
            int uh = unit.GetLength(0), uw = unit.GetLength(1);
            if (uw > contentWidth)
            {
                double factor = (double)contentWidth / uw;
                unit = ImageUtils.Resize(unit, contentWidth, Math.Max(1, (int)Math.Round(uh * factor)), false);
                uh = unit.GetLength(0); uw = unit.GetLength(1);
            }
            int scaledGap = Math.Max(0, item.GapBefore);
            if (x > margin && x + scaledGap + uw > outputWidth - margin) { NextLine(); scaledGap = 0; }
            if (y + uh > outputHeight - margin) NewPage();
            x += scaledGap;
            ImageUtils.Paste(page, unit, x, y);
            placements.Add(new Placement { Unit = index, Page = pageIndex, X = x, Y = y, Width = uw, Height = uh, GapBefore = scaledGap });
            x += uw; currentLineHeight = Math.Max(currentLineHeight, uh);
        }
        pages.Add(page);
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
        var units = new List<object>(); var unitDebug = new List<object>(); var lineUnitCounts = new List<int>(); var segmentedBoxes = new List<(int X1, int Y1, int X2, int Y2)>();
        var sourceGaps = new List<int>();
        for (int i = 0; i < lines.Count - 1; i++) sourceGaps.Add(Math.Max(0, lines[i + 1].Y1 - lines[i].Y2 - 1));
        var normalGaps = sourceGaps.Where(g => g <= Math.Max(8, medianHeight * 1.2)).Select(g => (double)g).ToArray();
        double medianSourceGap = normalGaps.Length > 0 ? Median(normalGaps) : medianHeight * .35;
        double paragraphBreakThreshold = Math.Max(medianHeight, medianSourceGap * 2.8);
        for (int li = 0; li < lines.Count; li++)
        {
            var line = lines[li];
            if (li > 0)
            {
                int gapBeforeLine = sourceGaps[li - 1];
                var previousMetrics = li - 1 < multilineResult.Lines.Count ? multilineResult.Lines[li - 1] : null;
                bool paragraphSignal = gapBeforeLine > paragraphBreakThreshold;
                if (previousMetrics is not null && previousMetrics.ShortLine) paragraphSignal |= gapBeforeLine > medianHeight * .45;
                if (paragraphSignal)
                {
                    units.Add("paragraph");
                    unitDebug.Add(new { paragraph_break_before_line = li, source_gap = gapBeforeLine, reason = "large_vertical_gap_or_short_previous_line" });
                }
            }
            var boxes = segment_line_units(mask, line);
            lineUnitCounts.Add(boxes.Count);
            // 保存每个字符切割单元的原图坐标。
            segmentedBoxes.AddRange(boxes);
            var rawGaps = new List<int>();
            for (int j = 1; j < boxes.Count; j++) rawGaps.Add(Math.Max(0, boxes[j].X1 - boxes[j - 1].X2 - 1));
            var positiveGaps = rawGaps.Where(g => g > 0).Select(g => (double)g).ToArray();
            double gapLimit = positiveGaps.Length > 0 ? Math.Max(Median(positiveGaps) * 1.8, Percentile(positiveGaps, 75)) : 0;
            for (int bi = 0; bi < boxes.Count; bi++)
            {
                var box = boxes[bi];
                int sourceGap = bi == 0 ? 0 : Math.Max(0, box.X1 - boxes[bi - 1].X2 - 1);
                int scaledGap = (int)Math.Round(sourceGap * scale);
                var crop = ImageUtils.ResizeCrop(gray, box, scale);
                units.Add(new LayoutUnit(crop, scaledGap, li, box));
                unitDebug.Add(new { source_line = li, source_box = new[] { box.X1, box.Y1, box.X2, box.Y2 }, source_gap_before = sourceGap,
                    gap_class = sourceGap > gapLimit ? "wide" : "normal", scaled_size = new[] { crop.GetLength(1), crop.GetLength(0) } });
            }
        }
        // 输出字符切割调试图。
        ImageUtils.SaveSegmentOverlay(
            gray,
            segmentedBoxes,
            Path.Combine(outputDir, "03__detected_segmented_units.png"));
        if (!units.Any(u => u is LayoutUnit)) throw new InvalidOperationException("Rows were detected but no glyph units could be segmented.");
        var ordinary = sourceGaps.Where(g => g <= Math.Max(8, medianHeight * 1.2)).Select(g => (double)g).ToArray();
        double medianGap = ordinary.Length > 0 ? Median(ordinary) : medianHeight * .35;
        int outputLineGap = Math.Max(2, (int)Math.Round(Math.Max(medianGap, medianHeight * .28) * scale));
        var (pages, placements) = paginate_units(units, outputWidth, outputHeight, margin, outputLineGap, (int)(outputLineGap * 1.5));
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
            SegmentedUnitCount = units.Count(u => u is LayoutUnit), ParagraphBreakCount = units.Count(u => u is string),
            UnitsPerSourceLine = lineUnitCounts, SourceLineBoxes = lines, MedianSourceLineHeight = medianHeight,
            EffectiveScale = scale, TargetXHeight = targetXHeight, OutputLineGap = outputLineGap,
            PageCount = pages.Count, Placements = placements, Units = unitDebug, MultilineAnalysis = multilineResult,
            Method = "image-preserving connected-glyph segmentation with source-gap-aware width wrapping and pagination; no OCR",
            FidelityNote = "Faithful port of the preceding Python reference implementation, not a complete faithful port of upstream k2pdfopt. TEXTROW filtering, adaptive word-gap threshold, exact WRAPBMP spacing/justification, column recursion and source mapping remain approximations or unimplemented."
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
