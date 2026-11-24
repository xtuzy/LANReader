using SkiaSharp;
using Tesseract;

namespace K2Reflow.Tesseract;

/// <summary>
/// 基于 Tesseract + 投影混合切分的布局与词框检测器：
/// 1) 仅使用单一 Word 级游标遍历，彻底避免多层 PageIterator 嵌套导致的重复/错位；
/// 2) 英文/数字直接采用 Tesseract Word 边界框，绝不拆断英文单词；
/// 3) 含中文的 Word 框不使用有重叠缺陷的 LSTM Symbol 框，而是结合灰度垂直投影无重叠切分为单字与标点。
/// </summary>
public sealed class TesseractLayoutDetector : ILayoutDetector, IDisposable
{
    private readonly TesseractEngine _engine;

    /// <summary>
    /// 是否仅使用纯布局分析（不识别文字内容）。设为 false 时可精准区分中/英文词与标点边界。
    /// </summary>
    public bool UseLayoutOnly { get; set; } = false;

    /// <summary>
    /// 初始化 Tesseract 布局检测器。
    /// </summary>
    /// <param name="tessdataPath">包含 chi_sim.traineddata / eng.traineddata 的目录路径；传 null 时自动在程序输出目录查找 tessdata。</param>
    /// <param name="language">语言包，中英混排推荐 "chi_sim+eng"。</param>
    public TesseractLayoutDetector(string? tessdataPath = null, string language = "chi_sim+eng")
    {
        string resolvedPath = ResolveTessdataPath(tessdataPath);
        _engine = new TesseractEngine(resolvedPath, language, EngineMode.Default);
    }

    private static string ResolveTessdataPath(string? tessdataPath)
    {
        if (!string.IsNullOrWhiteSpace(tessdataPath) && Directory.Exists(tessdataPath))
        {
            return Path.GetFullPath(tessdataPath);
        }

        string[] candidates =
        [
            Path.Combine(AppContext.BaseDirectory, "tessdata"),
            Path.Combine(Directory.GetCurrentDirectory(), "tessdata")
        ];

        foreach (var dir in candidates)
        {
            if (Directory.Exists(dir))
            {
                return dir;
            }
        }

        throw new DirectoryNotFoundException(
            $"未找到 tessdata 目录。请将 chi_sim.traineddata 与 eng.traineddata 放入 '{Path.Combine(AppContext.BaseDirectory, "tessdata")}'，或显式传入有效的 tessdataPath。");
    }

    public List<PageRegion> Detect(SKBitmap preparedPage, ReflowOptions options)
    {
        using var pix = ToPix(preparedPage);
        using var page = _engine.Process(pix, PageSegMode.Auto);

        var gray = GrayBitmap.FromSKBitmap(preparedPage);
        var regions = new List<PageRegion>();

        if (UseLayoutOnly)
        {
            using var iter = page.AnalyseLayout();
            ExtractWords(iter, null, gray, regions, options);
        }
        else
        {
            using var iter = page.GetIterator();
            ExtractWords(iter, iter, gray, regions, options);
        }

        regions.RemoveAll(r => r.Rows.Count == 0);
        return regions;
    }

    private static void ExtractWords(
        PageIterator iter,
        ResultIterator? resultIter,
        GrayBitmap gray,
        List<PageRegion> regions,
        ReflowOptions options)
    {
        iter.Begin();

        PageRegion? currentRegion = null;
        TextRow? currentRow = null;
        Rect currentBlockBox = default;
        Rect currentLineBox = default;
        int prevRightInLine = 0;

        do
        {
            if (!iter.TryGetBoundingBox(PageIteratorLevel.Block, out var blockBox))
            {
                continue;
            }

            bool isNewBlock = currentRegion is null
                || iter.IsAtBeginningOf(PageIteratorLevel.Block)
                || !blockBox.Equals(currentBlockBox);

            if (isNewBlock)
            {
                currentBlockBox = blockBox;
                currentRegion = new PageRegion(ClampRect(ToRectI(blockBox), gray.Width, gray.Height));
                regions.Add(currentRegion);
                currentRow = null;

                var blockType = iter.BlockType;
                bool isNonTextBlock = blockType is PolyBlockType.FlowingImage
                    or PolyBlockType.HeadingImage
                    or PolyBlockType.PullOutImage
                    or PolyBlockType.Table
                    or PolyBlockType.HorizontalLine
                    or PolyBlockType.VerticalLine;

                if (isNonTextBlock)
                {
                    var figRect = currentRegion.Bounds;
                    if (!figRect.IsEmpty)
                    {
                        var figRow = new TextRow(figRect, isFigure: true)
                        {
                            IsParagraphStart = true,
                            IsParagraphEnd = true
                        };
                        figRow.Words.Add(new WordToken
                        {
                            SourceRect = figRect,
                            TopOffsetInRow = 0,
                            RowHeight = figRect.Height,
                            GapBeforeRatio = 0f,
                            IsFigure = true,
                            StartsParagraph = true,
                            EndsParagraph = true
                        });
                        currentRegion.Rows.Add(figRow);
                    }
                    continue;
                }
            }

            if (currentRegion is null) continue;

            // 非文本块只处理一次
            if (currentRegion.Rows.Count > 0 && currentRegion.Rows[^1].IsFigure)
            {
                continue;
            }

            if (!iter.TryGetBoundingBox(PageIteratorLevel.TextLine, out var lineBox))
            {
                continue;
            }

            bool isNewLine = currentRow is null
                || iter.IsAtBeginningOf(PageIteratorLevel.TextLine)
                || !lineBox.Equals(currentLineBox);

            if (isNewLine)
            {
                currentLineBox = lineBox;
                var lineRect = ClampRect(ToRectI(lineBox), gray.Width, gray.Height);
                if (lineRect.IsEmpty) continue;

                currentRow = new TextRow(lineRect, isFigure: false)
                {
                    IsParagraphStart = iter.IsAtBeginningOf(PageIteratorLevel.Para),
                    IsParagraphEnd = iter.IsAtFinalOf(PageIteratorLevel.Para, PageIteratorLevel.TextLine)
                };
                currentRegion.Rows.Add(currentRow);
                prevRightInLine = lineRect.X;
            }

            if (currentRow is null) continue;

            if (!iter.TryGetBoundingBox(PageIteratorLevel.Word, out var wordBox))
            {
                continue;
            }

            var wr = ClampRect(ToRectI(wordBox), gray.Width, gray.Height);
            if (wr.IsEmpty) continue;

            string? wordText = resultIter?.GetText(PageIteratorLevel.Word)?.Trim();
            bool containsCjk = !string.IsNullOrEmpty(wordText) && ContainsCjk(wordText);

            if (containsCjk && wr.Width > currentRow.Bounds.Height * 1.35f)
            {
                // 含中文的宽 Word 框：用无重叠灰度垂直投影切分为单字与标点，避免 LSTM Symbol 框重影
                var splitRects = SplitCjkWordByProjection(gray, wr, currentRow.Bounds.Height, options.WhiteThreshold);
                foreach (var sr in splitRects)
                {
                    int gap = currentRow.Words.Count == 0 ? 0 : Math.Max(0, sr.X - prevRightInLine);
                    prevRightInLine = sr.Right;

                    currentRow.Words.Add(new WordToken
                    {
                        SourceRect = sr,
                        TopOffsetInRow = Math.Max(0, sr.Y - currentRow.Bounds.Y),
                        RowHeight = Math.Max(1, currentRow.Bounds.Height),
                        GapBeforeRatio = currentRow.Words.Count == 0
                            ? 0f
                            : Math.Min(0.14f, gap / (float)Math.Max(1, currentRow.Bounds.Height)),
                        IsFigure = false,
                        StartsParagraph = currentRow.IsParagraphStart && currentRow.Words.Count == 0
                    });
                }
            }
            else
            {
                // 英文完整单词 / 数字 / 单个中文字符
                int gap = currentRow.Words.Count == 0 ? 0 : Math.Max(0, wr.X - prevRightInLine);
                prevRightInLine = wr.Right;

                float gapRatio = currentRow.Words.Count == 0
                    ? 0f
                    : (containsCjk
                        ? Math.Min(0.14f, gap / (float)Math.Max(1, currentRow.Bounds.Height))
                        : Math.Max(0.22f, gap / (float)Math.Max(1, currentRow.Bounds.Height)));

                currentRow.Words.Add(new WordToken
                {
                    SourceRect = wr,
                    TopOffsetInRow = Math.Max(0, wr.Y - currentRow.Bounds.Y),
                    RowHeight = Math.Max(1, currentRow.Bounds.Height),
                    GapBeforeRatio = gapRatio,
                    IsFigure = false,
                    StartsParagraph = currentRow.IsParagraphStart && currentRow.Words.Count == 0
                });
            }

            if (currentRow.IsParagraphEnd && currentRow.Words.Count > 0)
            {
                currentRow.Words[^1].EndsParagraph = true;
            }

        } while (iter.Next(PageIteratorLevel.Word));
    }

    /// <summary>
    /// 对 Tesseract 合并成一块的中文 Word 框，按无重叠灰度垂直投影精确切分为单字与标点。
    /// </summary>
    private static List<RectI> SplitCjkWordByProjection(
        GrayBitmap gray,
        RectI wordRect,
        int rowHeight,
        byte whiteThreshold)
    {
        var vProj = gray.ComputeVerticalProjection(wordRect, whiteThreshold);
        int noiseLimit = Math.Max(0, (int)Math.Floor(wordRect.Height * 0.002));

        // 1. 找出所有垂直墨迹连通段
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

        if (segments.Count == 0)
        {
            return [wordRect];
        }

        // 2. 合并同一汉字内部的左右偏旁微缝（仅当合并后宽度 <= 1.2 * rowHeight 时才合并）
        int microGap = Math.Max(1, rowHeight / 10);
        var chars = new List<(int start, int end)> { segments[0] };
        for (int i = 1; i < segments.Count; i++)
        {
            var prev = chars[^1];
            var curr = segments[i];
            int gap = curr.start - prev.end;
            int mergedW = curr.end - prev.start;

            bool prevNarrow = (prev.end - prev.start) < rowHeight * 0.62;
            bool currNarrow = (curr.end - curr.start) < rowHeight * 0.62;

            if (gap <= microGap && (mergedW <= rowHeight * 1.18 || (prevNarrow && currNarrow && mergedW <= rowHeight * 1.28)))
            {
                chars[^1] = (prev.start, curr.end);
            }
            else
            {
                chars.Add(curr);
            }
        }

        // 3. 若仍有极少数粘连超过 1.45 * rowHeight 的字块，在期望字宽波谷处做无重叠切分
        var finalSpans = new List<(int start, int end)>();
        int valleyMax = Math.Max(1, (int)(rowHeight * 0.12));
        foreach (var (s, e) in chars)
        {
            int cur = s;
            while (e - cur > rowHeight * 1.45)
            {
                int minX = cur + Math.Max(4, (int)(rowHeight * 0.65));
                int maxX = Math.Min(e - 4, cur + (int)(rowHeight * 1.25));
                if (minX >= maxX) break;

                int bestX = -1;
                int bestVal = int.MaxValue;
                int target = cur + rowHeight;
                for (int x = minX; x <= maxX; x++)
                {
                    if (vProj[x] < bestVal || (vProj[x] == bestVal && Math.Abs(x - target) < Math.Abs(bestX - target)))
                    {
                        bestVal = vProj[x];
                        bestX = x;
                    }
                }

                if (bestX > cur + 2 && bestVal <= valleyMax)
                {
                    finalSpans.Add((cur, bestX));
                    cur = bestX;
                }
                else
                {
                    break;
                }
            }
            finalSpans.Add((cur, e));
        }

        // 4. 转为源图绝对矩形（不越界、不重叠）
        var result = new List<RectI>(finalSpans.Count);
        foreach (var (s, e) in finalSpans)
        {
            var r = RectI.FromLTRB(wordRect.X + s, wordRect.Y, wordRect.X + e, wordRect.Bottom);
            if (!r.IsEmpty)
            {
                result.Add(r);
            }
        }

        return result.Count > 0 ? result : [wordRect];
    }

    private static bool ContainsCjk(string text)
    {
        foreach (char ch in text)
        {
            if (ch is (>= '\u4E00' and <= '\u9FFF') or (>= '\u3000' and <= '\u303F') or (>= '\uFF00' and <= '\uFFEF'))
            {
                return true;
            }
        }
        return false;
    }

    private static RectI ClampRect(RectI r, int maxW, int maxH)
    {
        int x1 = Math.Clamp(r.X, 0, maxW);
        int y1 = Math.Clamp(r.Y, 0, maxH);
        int x2 = Math.Clamp(r.Right, 0, maxW);
        int y2 = Math.Clamp(r.Bottom, 0, maxH);
        return RectI.FromLTRB(x1, y1, x2, y2);
    }

    private static RectI ToRectI(Rect r) => RectI.FromLTRB(r.X1, r.Y1, r.X2, r.Y2);

    private static Pix ToPix(SKBitmap bitmap)
    {
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return Pix.LoadFromMemory(data.ToArray());
    }

    public void Dispose()
    {
        _engine.Dispose();
    }
}
