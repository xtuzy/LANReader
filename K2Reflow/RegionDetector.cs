namespace K2Reflow;

/// <summary>
/// 区域与文本行检测器（对应 k2pdfopt 的 bmpregion / pageregions 切分逻辑）。
/// </summary>
internal static class RegionDetector
{
    /// <summary>
    /// 紧致裁剪矩形四周的空白边距。
    /// </summary>
    public static RectI TrimWhiteSpace(GrayBitmap gray, RectI bounds, byte whiteThreshold)
    {
        if (bounds.IsEmpty) return bounds;

        var hProj = gray.ComputeHorizontalProjection(bounds, whiteThreshold);
        int top = 0;
        while (top < hProj.Length && hProj[top] == 0) top++;
        if (top == hProj.Length) return new RectI(bounds.X, bounds.Y, 0, 0);

        int bottom = hProj.Length - 1;
        while (bottom > top && hProj[bottom] == 0) bottom--;

        var vRect = RectI.FromLTRB(bounds.X, bounds.Y + top, bounds.Right, bounds.Y + bottom + 1);
        var vProj = gray.ComputeVerticalProjection(vRect, whiteThreshold);
        int left = 0;
        while (left < vProj.Length && vProj[left] == 0) left++;
        int right = vProj.Length - 1;
        while (right > left && vProj[right] == 0) right--;

        return RectI.FromLTRB(
            bounds.X + left,
            bounds.Y + top,
            bounds.X + right + 1,
            bounds.Y + bottom + 1);
    }

    /// <summary>
    /// 检测页面中的主要区域（递归 X-Y 切分支持多栏与跨栏标题）。
    /// </summary>
    public static List<PageRegion> DetectRegions(GrayBitmap gray, ReflowOptions options)
    {
        var pageBounds = new RectI(0, 0, gray.Width, gray.Height);
        var contentBounds = options.AutoCropMargins
            ? TrimWhiteSpace(gray, pageBounds, options.WhiteThreshold)
            : pageBounds;

        if (contentBounds.IsEmpty)
        {
            return [];
        }

        var regions = new List<PageRegion>();
        SplitRecursive(gray, contentBounds, options, depth: 0, regions);

        // 对每个区域检测文本行与插图
        int figMinHeightPx = Math.Max(24, (int)Math.Round(options.FigureMinHeightInches * options.SourceDpi));
        foreach (var region in regions)
        {
            DetectRowsInRegion(gray, region, options, figMinHeightPx);
        }

        // 移除空区域
        regions.RemoveAll(r => r.Rows.Count == 0);
        return regions;
    }

    private static void SplitRecursive(
        GrayBitmap gray,
        RectI bounds,
        ReflowOptions options,
        int depth,
        List<PageRegion> output)
    {
        var trimmed = TrimWhiteSpace(gray, bounds, options.WhiteThreshold);
        if (trimmed.IsEmpty) return;

        if (options.MaxColumns <= 1 || depth >= 5)
        {
            output.Add(new PageRegion(trimmed));
            return;
        }

        // 自适应最小栏间距：兼顾高 DPI (300dpi -> ~30px) 与低 DPI/截图 (800px宽 -> ~8..14px)
        int inchGapPx = (int)Math.Round(options.ColumnGapMinInches * options.SourceDpi);
        int adaptiveGapPx = Math.Max(6, Math.Min(inchGapPx, Math.Max(8, trimmed.Width / 55)));

        // 1. 先尝试垂直切分（寻找贯通的垂直空白沟槽，拆分为左右分栏）
        var vSplit = FindBestVerticalGap(gray, trimmed, adaptiveGapPx, options.WhiteThreshold);
        if (vSplit.HasValue)
        {
            int splitX = vSplit.Value;
            var leftRect = RectI.FromLTRB(trimmed.X, trimmed.Y, splitX, trimmed.Bottom);
            var rightRect = RectI.FromLTRB(splitX, trimmed.Y, trimmed.Right, trimmed.Bottom);

            SplitRecursive(gray, leftRect, options, depth + 1, output);
            SplitRecursive(gray, rightRect, options, depth + 1, output);
            return;
        }

        // 2. 若整块无法直接垂直切分（例如顶部有跨栏大标题 + 下方双栏正文，或下方有跨栏图注），
        // 按显著的水平空白带分段后再各自递归检测分栏
        var hBands = FindMajorHorizontalBands(gray, trimmed, options);
        if (hBands.Count > 1)
        {
            foreach (var band in hBands)
            {
                SplitRecursive(gray, band, options, depth + 1, output);
            }
            return;
        }

        // 3. 若整块仍包含双栏但偶发一两行跨栏噪点/页脚粘连，尝试基于行局部投影的“高占比中缝”切分
        var partialSplit = FindDominantVerticalGutter(gray, trimmed, adaptiveGapPx, options);
        if (partialSplit.HasValue)
        {
            var (splitYTop, splitYBottom) = partialSplit.Value;
            if (splitYTop > trimmed.Y + 4)
            {
                SplitRecursive(gray, RectI.FromLTRB(trimmed.X, trimmed.Y, trimmed.Right, splitYTop), options, depth + 1, output);
            }
            var midRect = RectI.FromLTRB(trimmed.X, splitYTop, trimmed.Right, splitYBottom);
            var midSplitX = FindBestVerticalGap(gray, midRect, adaptiveGapPx, options.WhiteThreshold);
            if (midSplitX.HasValue)
            {
                SplitRecursive(gray, RectI.FromLTRB(midRect.X, midRect.Y, midSplitX.Value, midRect.Bottom), options, depth + 1, output);
                SplitRecursive(gray, RectI.FromLTRB(midSplitX.Value, midRect.Y, midRect.Right, midRect.Bottom), options, depth + 1, output);
            }
            else
            {
                output.Add(new PageRegion(midRect));
            }
            if (splitYBottom < trimmed.Bottom - 4)
            {
                SplitRecursive(gray, RectI.FromLTRB(trimmed.X, splitYBottom, trimmed.Right, trimmed.Bottom), options, depth + 1, output);
            }
            return;
        }

        output.Add(new PageRegion(trimmed));
    }

    /// <summary>
    /// 在区域内寻找最宽的、且足够干净的垂直分栏空白沟槽。
    /// </summary>
    private static int? FindBestVerticalGap(GrayBitmap gray, RectI rect, int minGapPx, byte whiteThreshold)
    {
        if (rect.Width < minGapPx * 4 || rect.Height < 20) return null;

        var vProj = gray.ComputeVerticalProjection(rect, whiteThreshold);
        // 允许极少量扫描噪点（<= 高度的 0.8%，至少 1px）
        int noiseLimit = Math.Max(1, (int)(rect.Height * 0.008));

        int bestCenter = -1;
        double bestScore = -1;

        // 避开最左和最右 12% 边缘（防止缩进误切为分栏）
        int margin = Math.Max(minGapPx, (int)(rect.Width * 0.12));
        int x = margin;
        int limit = rect.Width - margin;

        while (x < limit)
        {
            if (vProj[x] <= noiseLimit)
            {
                int start = x;
                while (x < limit && vProj[x] <= noiseLimit)
                {
                    x++;
                }
                int gapW = x - start;
                if (gapW >= minGapPx)
                {
                    // 优先选择既宽又靠近水平中心对称的沟槽
                    double centerDist = Math.Abs((start + gapW / 2.0) - rect.Width / 2.0) / rect.Width;
                    double score = gapW * (1.2 - centerDist);
                    if (score > bestScore)
                    {
                        bestScore = score;
                        bestCenter = rect.X + start + gapW / 2;
                    }
                }
            }
            else
            {
                x++;
            }
        }

        return bestCenter >= 0 ? bestCenter : null;
    }

    /// <summary>
    /// 当区域整体未能完全垂直切分时，检查中间某段高度是否具有明显贯通的垂直空白沟槽（对应 -ch）。
    /// </summary>
    private static (int topY, int bottomY)? FindDominantVerticalGutter(
        GrayBitmap gray,
        RectI rect,
        int minGapPx,
        ReflowOptions options)
    {
        if (rect.Width < minGapPx * 4 || rect.Height < 80) return null;

        // 按 8px 步长扫描水平条带，找出存在垂直空白沟槽的最长连续垂直区间
        int bandH = Math.Max(16, rect.Height / 20);
        int margin = Math.Max(minGapPx, (int)(rect.Width * 0.15));
        int midStart = rect.X + margin;
        int midEnd = rect.Right - margin;
        if (midEnd <= midStart + minGapPx) return null;

        // 对每一行统计是否在中缝区域有连续 >= minGapPx 的空白
        int bestRunStart = -1;
        int bestRunLen = 0;
        int curRunStart = -1;

        for (int y = rect.Y; y < rect.Bottom; y++)
        {
            int rowBase = y * gray.Width;
            int whiteRun = 0;
            bool hasGutter = false;
            for (int x = midStart; x < midEnd; x++)
            {
                if (gray.Pixels[rowBase + x] >= options.WhiteThreshold)
                {
                    whiteRun++;
                    if (whiteRun >= minGapPx)
                    {
                        hasGutter = true;
                        break;
                    }
                }
                else
                {
                    whiteRun = 0;
                }
            }

            if (hasGutter)
            {
                if (curRunStart < 0) curRunStart = y;
            }
            else if (curRunStart >= 0)
            {
                int len = y - curRunStart;
                if (len > bestRunLen)
                {
                    bestRunLen = len;
                    bestRunStart = curRunStart;
                }
                curRunStart = -1;
            }
        }

        if (curRunStart >= 0)
        {
            int len = rect.Bottom - curRunStart;
            if (len > bestRunLen)
            {
                bestRunLen = len;
                bestRunStart = curRunStart;
            }
        }

        if (bestRunStart >= 0 && bestRunLen >= rect.Height * options.ColumnHeightMinRatio && bestRunLen >= bandH * 2)
        {
            return (bestRunStart, bestRunStart + bestRunLen);
        }

        return null;
    }

    /// <summary>
    /// 寻找显著的水平空白带（用于分离跨栏标题与下方多栏正文）。
    /// </summary>
    private static List<RectI> FindMajorHorizontalBands(GrayBitmap gray, RectI rect, ReflowOptions options)
    {
        var hProj = gray.ComputeHorizontalProjection(rect, options.WhiteThreshold);
        int noiseLimit = Math.Max(0, (int)Math.Floor(rect.Width * options.RowGapThreshold));

        // 统计所有空白行段的长度分布，大于中位行距 1.8 倍的空白视为大段分隔
        var gapLengths = new List<int>();
        int run = 0;
        bool seenInk = false;
        for (int y = 0; y < rect.Height; y++)
        {
            if (hProj[y] <= noiseLimit)
            {
                if (seenInk) run++;
            }
            else
            {
                if (run > 0) gapLengths.Add(run);
                run = 0;
                seenInk = true;
            }
        }

        int typicalLineGap = gapLengths.Count > 0 ? gapLengths.OrderBy(g => g).ElementAt(gapLengths.Count / 2) : 8;
        int majorGapPx = Math.Max(12, (int)Math.Ceiling(typicalLineGap * 1.9));

        var bands = new List<RectI>();
        int bandStart = -1;
        int whiteRun = 0;

        for (int y = 0; y < rect.Height; y++)
        {
            bool isBlank = hProj[y] <= noiseLimit;
            if (!isBlank)
            {
                if (bandStart < 0)
                {
                    bandStart = y;
                }
                whiteRun = 0;
            }
            else if (bandStart >= 0)
            {
                whiteRun++;
                if (whiteRun >= majorGapPx)
                {
                    int bandEnd = y - whiteRun + 1;
                    if (bandEnd > bandStart)
                    {
                        bands.Add(RectI.FromLTRB(rect.X, rect.Y + bandStart, rect.Right, rect.Y + bandEnd));
                    }
                    bandStart = -1;
                    whiteRun = 0;
                }
            }
        }

        if (bandStart >= 0)
        {
            bands.Add(RectI.FromLTRB(rect.X, rect.Y + bandStart, rect.Right, rect.Bottom));
        }

        return bands;
    }

    /// <summary>
    /// 在单个栏区域内切分出连续的文本行，并合并细小声调/标点碎片，标记插图行与段落边界。
    /// </summary>
    private static void DetectRowsInRegion(
        GrayBitmap gray,
        PageRegion region,
        ReflowOptions options,
        int figMinHeightPx)
    {
        var bounds = region.Bounds;
        var hProj = gray.ComputeHorizontalProjection(bounds, options.WhiteThreshold);
        int noiseLimit = Math.Max(0, (int)Math.Floor(bounds.Width * options.RowGapThreshold));

        var rawRows = new List<(int top, int bottom)>();
        int start = -1;
        for (int y = 0; y < hProj.Length; y++)
        {
            if (hProj[y] > noiseLimit)
            {
                if (start < 0) start = y;
            }
            else if (start >= 0)
            {
                rawRows.Add((start, y));
                start = -1;
            }
        }
        if (start >= 0)
        {
            rawRows.Add((start, hProj.Length));
        }

        if (rawRows.Count == 0) return;

        // 合并垂直距离极近的细小碎片（例如 i/j 上的点、拼音声调、中文偏旁上下分离）
        var merged = new List<(int top, int bottom)> { rawRows[0] };
        int mergeGapLimit = Math.Max(3, options.MinRowHeightPx);

        for (int i = 1; i < rawRows.Count; i++)
        {
            var prev = merged[^1];
            var curr = rawRows[i];
            int prevH = prev.bottom - prev.top;
            int currH = curr.bottom - curr.top;
            int gap = curr.top - prev.bottom;

            bool isTinyFragment = prevH < options.MinRowHeightPx || currH < options.MinRowHeightPx;
            if (isTinyFragment && gap <= mergeGapLimit)
            {
                merged[^1] = (prev.top, curr.bottom);
            }
            else
            {
                merged.Add(curr);
            }
        }

        // 计算中位行高，用于辅助段落缩进/段尾短行判断
        var heights = merged.Select(r => r.bottom - r.top).OrderBy(h => h).ToList();
        int medianRowHeight = heights[heights.Count / 2];

        foreach (var (top, bottom) in merged)
        {
            var rowRect = RectI.FromLTRB(bounds.X, bounds.Y + top, bounds.Right, bounds.Y + bottom);
            var trimmedRow = TrimWhiteSpace(gray, rowRect, options.WhiteThreshold);
            if (trimmedRow.IsEmpty || trimmedRow.Height < 2) continue;

            bool isFigure = trimmedRow.Height >= figMinHeightPx && trimmedRow.Height > medianRowHeight * 2.5;
            region.Rows.Add(new TextRow(trimmedRow, isFigure));
        }

        // 段落起止检测：首行缩进（左边界明显右移）或前一行显著短于栏宽
        int indentThreshold = Math.Max(8, medianRowHeight);
        int shortLineThreshold = Math.Max(16, bounds.Width / 5);

        for (int i = 0; i < region.Rows.Count; i++)
        {
            var row = region.Rows[i];
            if (i == 0)
            {
                row.IsParagraphStart = true;
            }
            else
            {
                var prev = region.Rows[i - 1];
                bool prevEndedEarly = (bounds.Right - prev.Bounds.Right) > shortLineThreshold;
                bool currIndented = (row.Bounds.X - bounds.X) > indentThreshold;
                int verticalGap = row.Bounds.Y - prev.Bounds.Bottom;
                bool extraVerticalGap = verticalGap > medianRowHeight * 0.9;

                if (prev.IsFigure || row.IsFigure || prevEndedEarly || currIndented || extraVerticalGap)
                {
                    prev.IsParagraphEnd = true;
                    row.IsParagraphStart = true;
                }
            }

            if (i == region.Rows.Count - 1)
            {
                row.IsParagraphEnd = true;
            }
        }
    }
}
