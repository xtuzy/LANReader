namespace K2Reflow;

/// <summary>
/// 页面重排排版引擎：将源页面切分出的词块与插图按目标尺寸进行换行、对齐与分页。
/// </summary>
internal static class PageReflower
{
    internal sealed record SourceTokenStream(int SourcePageIndex, List<WordToken> Tokens);

    /// <summary>
    /// 将一个或多个源页面的词块流重排为目标输出页面布局列表。
    /// </summary>
    public static List<ReflowedPageLayout> Reflow(
        IReadOnlyList<SourceTokenStream> streams,
        ReflowOptions options)
    {
        var pages = new List<ReflowedPageLayout>();
        var currentPage = new ReflowedPageLayout();
        float cursorY = options.OutputMarginTopPx;
        float maxBottomY = options.OutputHeightPx - options.OutputMarginBottomPx;
        float contentWidth = options.ContentWidthPx;
        float scale = options.EffectiveScaleFactor;

        foreach (var stream in streams)
        {
            var lines = BuildOutputLines(stream.SourcePageIndex, stream.Tokens, contentWidth, scale, options);

            foreach (var line in lines)
            {
                if (currentPage.Placements.Count > 0 && cursorY + line.Height > maxBottomY)
                {
                    pages.Add(currentPage);
                    currentPage = new ReflowedPageLayout();
                    cursorY = options.OutputMarginTopPx;
                }

                foreach (var p in line.Placements)
                {
                    currentPage.Placements.Add(new OutputPlacement
                    {
                        SourcePageIndex = p.SourcePageIndex,
                        SourceRect = p.SourceRect,
                        DestX = p.DestX,
                        DestY = cursorY + p.DestY,
                        DestWidth = p.DestWidth,
                        DestHeight = p.DestHeight
                    });
                }

                float extraParaGap = line.EndsParagraph && !line.IsFigureLine
                    ? line.Height * options.ParagraphSpacingFactor
                    : 0f;

                cursorY += line.Height * (line.IsFigureLine ? 1.08f : options.LineSpacingFactor) + extraParaGap;
            }

            if (options.BreakAfterSourcePage && currentPage.Placements.Count > 0)
            {
                pages.Add(currentPage);
                currentPage = new ReflowedPageLayout();
                cursorY = options.OutputMarginTopPx;
            }
        }

        if (currentPage.Placements.Count > 0 || pages.Count == 0)
        {
            pages.Add(currentPage);
        }

        return pages;
    }

    private static List<OutputLine> BuildOutputLines(
        int sourcePageIndex,
        List<WordToken> tokens,
        float contentWidth,
        float scale,
        ReflowOptions options)
    {
        var lines = new List<OutputLine>();
        var lineTokens = new List<(WordToken token, float w, float h, float topOffset, float rowH, float baseGap)>();
        float currentLineW = 0f;

        float ComputeBaseGap(WordToken prev, WordToken curr, float rowH)
        {
            if (prev.HasTrailingHyphen) return 0f;
            // 若原行中两块之间原本是紧凑字间距（中文字符间），则使用紧凑字距而非英文大空格
            if (curr.GapBeforeRatio < 0.18f)
            {
                return Math.Max(1.0f, rowH * Math.Min(0.10f, Math.Max(0.06f, curr.GapBeforeRatio)));
            }
            return rowH * options.WordSpacingRatio;
        }

        void FlushTextLine(bool isParagraphEnd)
        {
            if (lineTokens.Count == 0) return;

            float maxRowH = lineTokens.Max(t => t.rowH);
            float totalTokenW = lineTokens.Sum(t => t.w);
            float totalBaseGapW = lineTokens.Skip(1).Sum(t => t.baseGap);
            float naturalLineW = totalTokenW + totalBaseGapW;

            var justification = options.Justification == TextJustification.Auto
                ? TextJustification.Left
                : options.Justification;

            float startX = options.OutputMarginLeftPx;
            float extraPerGap = 0f;

            if (justification == TextJustification.Center)
            {
                startX += Math.Max(0f, (contentWidth - naturalLineW) / 2f);
            }
            else if (justification == TextJustification.Right)
            {
                startX += Math.Max(0f, contentWidth - naturalLineW);
            }
            else if (justification == TextJustification.Full && !isParagraphEnd && lineTokens.Count > 1)
            {
                float slack = contentWidth - naturalLineW;
                if (slack > 0 && slack < contentWidth * 0.45f)
                {
                    float candidateExtra = slack / (lineTokens.Count - 1);
                    // 限制单间隙最大额外拉伸，避免出现畸形大空洞
                    extraPerGap = Math.Min(candidateExtra, maxRowH * 0.35f);
                }
            }

            var outLine = new OutputLine
            {
                ContentWidth = naturalLineW,
                Height = maxRowH,
                IsFigureLine = false,
                EndsParagraph = isParagraphEnd
            };

            float x = startX;
            for (int i = 0; i < lineTokens.Count; i++)
            {
                if (i > 0)
                {
                    x += lineTokens[i].baseGap + extraPerGap;
                }
                var (tok, w, h, topOffset, _, _) = lineTokens[i];
                outLine.Placements.Add(new OutputPlacement
                {
                    SourcePageIndex = sourcePageIndex,
                    SourceRect = tok.EffectiveSourceRect,
                    DestX = x,
                    DestY = topOffset,
                    DestWidth = w,
                    DestHeight = h
                });
                x += w;
            }

            lines.Add(outLine);
            lineTokens.Clear();
            currentLineW = 0f;
        }

        foreach (var token in tokens)
        {
            if (token.IsFigure)
            {
                FlushTextLine(isParagraphEnd: true);

                float figW = token.SourceRect.Width * scale;
                float figH = token.SourceRect.Height * scale;

                if (options.FitTallFiguresToPage)
                {
                    float maxW = contentWidth;
                    float maxH = options.ContentHeightPx;
                    float ratio = Math.Min(1.0f, Math.Min(maxW / Math.Max(1f, figW), maxH / Math.Max(1f, figH)));
                    figW *= ratio;
                    figH *= ratio;
                }

                float figX = options.OutputMarginLeftPx;
                if (options.FigureJustification == TextJustification.Center)
                {
                    figX += Math.Max(0f, (contentWidth - figW) / 2f);
                }
                else if (options.FigureJustification == TextJustification.Right)
                {
                    figX += Math.Max(0f, contentWidth - figW);
                }

                var figLine = new OutputLine
                {
                    ContentWidth = figW,
                    Height = figH,
                    IsFigureLine = true,
                    EndsParagraph = true
                };
                figLine.Placements.Add(new OutputPlacement
                {
                    SourcePageIndex = sourcePageIndex,
                    SourceRect = token.SourceRect,
                    DestX = figX,
                    DestY = 0f,
                    DestWidth = figW,
                    DestHeight = figH
                });
                lines.Add(figLine);
                continue;
            }

            if (!options.WrapText)
            {
                float w = token.SourceRect.Width * scale;
                float h = token.SourceRect.Height * scale;
                if (w > contentWidth)
                {
                    float fit = contentWidth / w;
                    w *= fit;
                    h *= fit;
                }
                lineTokens.Add((token, w, h, 0f, h, 0f));
                FlushTextLine(token.EndsParagraph);
                continue;
            }

            if (token.StartsParagraph && lineTokens.Count > 0)
            {
                FlushTextLine(isParagraphEnd: true);
            }

            float tokW = token.SourceRect.Width * scale;
            float tokH = token.SourceRect.Height * scale;
            float tokTop = token.TopOffsetInRow * scale;
            float rowH = token.RowHeight * scale;

            if (tokW > contentWidth)
            {
                float shrink = contentWidth / tokW;
                tokW *= shrink;
                tokH *= shrink;
                tokTop *= shrink;
                rowH *= shrink;
            }

            float spaceNeeded = lineTokens.Count > 0
                ? ComputeBaseGap(lineTokens[^1].token, token, rowH)
                : 0f;

            if (lineTokens.Count > 0 && currentLineW + spaceNeeded + tokW > contentWidth)
            {
                FlushTextLine(isParagraphEnd: false);
                spaceNeeded = 0f;
            }

            lineTokens.Add((token, tokW, tokH, tokTop, rowH, spaceNeeded));
            currentLineW += spaceNeeded + tokW;

            if (token.EndsParagraph)
            {
                FlushTextLine(isParagraphEnd: true);
            }
        }

        FlushTextLine(isParagraphEnd: true);
        return lines;
    }
}
