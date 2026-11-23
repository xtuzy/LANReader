namespace K2Reflow;

/// <summary>
/// 文本行内单词/词块切分器（支持西文空格词切分与 CJK 方块字投影波谷切分）。
/// </summary>
internal static class WordDetector
{
    /// <summary>
    /// 对区域内所有文本行执行词切分；若禁用自动换行（WrapText=false），则整行作为单个块。
    /// </summary>
    public static void DetectWords(GrayBitmap gray, List<PageRegion> regions, ReflowOptions options)
    {
        foreach (var region in regions)
        {
            foreach (var row in region.Rows)
            {
                row.Words.Clear();

                if (row.IsFigure || !options.WrapText)
                {
                    row.Words.Add(new WordToken
                    {
                        SourceRect = row.Bounds,
                        TopOffsetInRow = 0,
                        RowHeight = row.Bounds.Height,
                        GapBeforeRatio = 0f,
                        IsFigure = row.IsFigure,
                        StartsParagraph = row.IsParagraphStart,
                        EndsParagraph = row.IsParagraphEnd
                    });
                    continue;
                }

                SplitRowIntoWords(gray, row, options);
            }
        }
    }

    private static void SplitRowIntoWords(GrayBitmap gray, TextRow row, ReflowOptions options)
    {
        var bounds = row.Bounds;
        int rowH = bounds.Height;
        var vProj = gray.ComputeVerticalProjection(bounds, options.WhiteThreshold);
        int noiseLimit = Math.Max(0, (int)Math.Floor(rowH * options.WordGapThreshold));

        // 1. 找出所有连续墨迹段
        var segments = new List<(int start, int end)>();
        int segStart = -1;
        for (int x = 0; x < vProj.Length; x++)
        {
            if (vProj[x] > noiseLimit)
            {
                if (segStart < 0) segStart = x;
            }
            else if (segStart >= 0)
            {
                segments.Add((segStart, x));
                segStart = -1;
            }
        }
        if (segStart >= 0)
        {
            segments.Add((segStart, vProj.Length));
        }

        if (segments.Count == 0) return;

        // 2. 第一步先合并极微小的偏旁/笔画内部缝隙（例如“记”“明”“从”左右部首间 1~2px 间隙），
        //    但注意不要把两个完整汉字（合并后宽度会超过 1.35 * rowH）强行粘成一个大块！
        int microGapPx = Math.Max(1, rowH / 10);
        var glyphs = new List<(int start, int end)> { segments[0] };
        for (int i = 1; i < segments.Count; i++)
        {
            var prev = glyphs[^1];
            var curr = segments[i];
            int gap = curr.start - prev.end;
            int mergedWidth = curr.end - prev.start;

            // 若两段间是极微缝隙，且合并后仍像单个字/窄字符（或左段明显只是偏旁碎片），才合并
            bool prevIsNarrowPart = (prev.end - prev.start) < rowH * 0.65;
            bool currIsNarrowPart = (curr.end - curr.start) < rowH * 0.65;

            if (gap <= microGapPx && (mergedWidth <= rowH * 1.25 || prevIsNarrowPart || currIsNarrowPart))
            {
                glyphs[^1] = (prev.start, curr.end);
            }
            else
            {
                glyphs.Add(curr);
            }
        }

        // 3. 判断本行是偏 CJK 方块字排版还是西文空格词排版
        bool isCjkDominant = IsCjkDominantRow(glyphs, rowH);

        List<(int start, int end)> wordSpans;
        if (isCjkDominant)
        {
            // 中文/日文行：保留每个单字或窄标点独立切分，若仍有超宽粘连汉字串则按周期性投影波谷拆开
            wordSpans = [];
            foreach (var g in glyphs)
            {
                int w = g.end - g.start;
                if (w > rowH * 1.45)
                {
                    SplitWideSpanAtValleys(vProj, g.start, g.end, rowH, wordSpans);
                }
                else
                {
                    wordSpans.Add(g);
                }
            }
        }
        else
        {
            // 西文行：按自适应词间距合并字母为完整单词
            int minWordGapPx = ComputeAdaptiveWordGapPx(glyphs, rowH);
            wordSpans = [glyphs[0]];
            for (int i = 1; i < glyphs.Count; i++)
            {
                var prev = wordSpans[^1];
                var curr = glyphs[i];
                int gap = curr.start - prev.end;
                if (gap < minWordGapPx)
                {
                    wordSpans[^1] = (prev.start, curr.end);
                }
                else
                {
                    wordSpans.Add(curr);
                }
            }
        }

        // 4. 生成 WordToken 并记录与前一个词块的原始间距比例
        int prevEnd = wordSpans[0].start;
        for (int i = 0; i < wordSpans.Count; i++)
        {
            var (s, e) = wordSpans[i];
            int rawGapPx = i == 0 ? 0 : Math.Max(0, s - prevEnd);
            prevEnd = e;

            var rawRect = RectI.FromLTRB(bounds.X + s, bounds.Y, bounds.X + e, bounds.Bottom);
            var trimmed = RegionDetector.TrimWhiteSpace(gray, rawRect, options.WhiteThreshold);
            if (trimmed.IsEmpty) continue;

            var token = new WordToken
            {
                SourceRect = trimmed,
                TopOffsetInRow = trimmed.Y - bounds.Y,
                RowHeight = rowH,
                GapBeforeRatio = i == 0 ? 0f : rawGapPx / (float)Math.Max(1, rowH),
                IsFigure = false,
                StartsParagraph = row.IsParagraphStart && i == 0,
                EndsParagraph = row.IsParagraphEnd && i == wordSpans.Count - 1
            };

            if (!isCjkDominant && options.DetectHyphens && !row.IsParagraphEnd && i == wordSpans.Count - 1)
            {
                TryStripTrailingHyphen(gray, token, rowH, options.WhiteThreshold);
            }

            row.Words.Add(token);
        }

        if (row.IsParagraphEnd && row.Words.Count > 0)
        {
            row.Words[^1].EndsParagraph = true;
        }
    }

    /// <summary>
    /// 根据块宽度分布判断当前行是否为 CJK（中文/日文等方块字）主导排版。
    /// </summary>
    private static bool IsCjkDominantRow(List<(int start, int end)> glyphs, int rowH)
    {
        if (glyphs.Count < 2) return false;

        int squareLikeCount = 0;
        int wideMergedCount = 0;
        foreach (var (s, e) in glyphs)
        {
            int w = e - s;
            if (w >= rowH * 0.65 && w <= rowH * 1.35)
            {
                squareLikeCount++;
            }
            if (w > rowH * 1.45)
            {
                wideMergedCount++;
            }
        }

        // 如果大部分独立墨迹块接近正方形，或者出现超宽粘连块（常见于无空格中文连续字符），按 CJK 切分
        return squareLikeCount * 2 >= glyphs.Count || wideMergedCount > 0;
    }

    /// <summary>
    /// 对粘连在一起的超宽汉字串，在周期性期望字宽位置附近寻找垂直投影波谷切分。
    /// </summary>
    private static void SplitWideSpanAtValleys(
        int[] vProj,
        int spanStart,
        int spanEnd,
        int rowH,
        List<(int start, int end)> output)
    {
        int totalW = spanEnd - spanStart;
        if (totalW <= rowH * 1.45)
        {
            output.Add((spanStart, spanEnd));
            return;
        }

        int cur = spanStart;
        int valleyMaxInk = Math.Max(1, (int)(rowH * 0.12));

        while (spanEnd - cur > rowH * 1.45)
        {
            int searchMin = cur + Math.Max(4, (int)(rowH * 0.65));
            int searchMax = Math.Min(spanEnd - 4, cur + (int)(rowH * 1.28));
            if (searchMin >= searchMax) break;

            int bestX = -1;
            int bestVal = int.MaxValue;
            int targetX = cur + rowH;

            for (int x = searchMin; x <= searchMax; x++)
            {
                int val = vProj[x];
                if (val < bestVal || (val == bestVal && Math.Abs(x - targetX) < Math.Abs(bestX - targetX)))
                {
                    bestVal = val;
                    bestX = x;
                }
            }

            if (bestX > cur + 2 && bestVal <= valleyMaxInk)
            {
                output.Add((cur, bestX));
                cur = bestX;
            }
            else
            {
                // 若此处没有明显波谷（可能是长英文词或公式），强制按约 1 个字宽处不切或跳出
                break;
            }
        }

        if (cur < spanEnd)
        {
            output.Add((cur, spanEnd));
        }
    }

    private static int ComputeAdaptiveWordGapPx(List<(int start, int end)> segments, int rowHeight)
    {
        int heuristic = Math.Max(3, (int)Math.Round(rowHeight * 0.22));
        if (segments.Count < 4) return heuristic;

        var gaps = new List<int>(segments.Count - 1);
        for (int i = 1; i < segments.Count; i++)
        {
            int g = segments[i].start - segments[i - 1].end;
            if (g > 0) gaps.Add(g);
        }

        if (gaps.Count < 3) return heuristic;
        gaps.Sort();

        int medianGap = gaps[gaps.Count / 2];
        int p80Gap = gaps[(int)(gaps.Count * 0.80)];

        if (p80Gap >= medianGap * 2 && p80Gap >= heuristic)
        {
            return Math.Max(3, (medianGap + p80Gap) / 2);
        }

        return heuristic;
    }

    private static void TryStripTrailingHyphen(
        GrayBitmap gray,
        WordToken token,
        int rowHeight,
        byte whiteThreshold)
    {
        var r = token.SourceRect;
        if (r.Width < rowHeight * 0.5) return;

        int checkW = Math.Min(r.Width, Math.Max(6, (int)(rowHeight * 0.55)));
        var tailRect = RectI.FromLTRB(r.Right - checkW, r.Y, r.Right, r.Bottom);
        var vProj = gray.ComputeVerticalProjection(tailRect, whiteThreshold);

        int rightInk = vProj.Length - 1;
        while (rightInk >= 0 && vProj[rightInk] == 0) rightInk--;
        if (rightInk <= 0) return;

        int leftInk = rightInk;
        while (leftInk >= 0 && vProj[leftInk] > 0) leftInk--;
        int hyphenStartInTail = leftInk + 1;
        int hyphenWidth = rightInk - hyphenStartInTail + 1;

        if (leftInk < 1 || hyphenWidth < 2 || hyphenWidth > rowHeight * 0.45) return;

        var hyphenAbs = RectI.FromLTRB(
            tailRect.X + hyphenStartInTail,
            r.Y,
            tailRect.X + rightInk + 1,
            r.Bottom);
        var trimmedHyphen = RegionDetector.TrimWhiteSpace(gray, hyphenAbs, whiteThreshold);
        if (trimmedHyphen.IsEmpty) return;

        double relCenterY = (trimmedHyphen.Y + trimmedHyphen.Height / 2.0 - r.Y) / Math.Max(1, r.Height);
        bool isFlat = trimmedHyphen.Width >= trimmedHyphen.Height * 1.1;
        bool isShortHeight = trimmedHyphen.Height <= Math.Max(4, rowHeight * 0.25);
        bool isVerticallyCentered = relCenterY is >= 0.30 and <= 0.72;

        if (isFlat && isShortHeight && isVerticallyCentered)
        {
            int newRight = tailRect.X + leftInk + 1;
            var withoutHyphen = RegionDetector.TrimWhiteSpace(
                gray,
                RectI.FromLTRB(r.X, r.Y, newRight, r.Bottom),
                whiteThreshold);

            if (!withoutHyphen.IsEmpty && withoutHyphen.Width >= 2)
            {
                token.SourceRect = withoutHyphen;
                token.HasTrailingHyphen = true;
            }
        }
    }
}
