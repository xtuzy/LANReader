using SkiaSharp;
using K2PdfOpt.NETv6.Analysis;
using K2PdfOpt.NETv6.Core;

namespace K2PdfOpt.NETv6.Layout;

/// <summary>
/// Word-level bitmap composer. It follows the central k2pdfopt idea of collecting
/// word images into a destination line and flushing that line when it no longer fits.
/// PDF I/O is deliberately outside this class.
/// </summary>
public sealed class WordWrapComposer
{
    private readonly TextRowDetector _rowDetector = new();
    private readonly WordGapAnalyzer _gapAnalyzer = new();
    private readonly RegionBreakAnalyzer _blockAnalyzer = new();
    private readonly MultilineLayoutAnalyzer _multilineAnalyzer = new();

    public IReadOnlyList<SKBitmap> ComposePages(SKBitmap source, K2PdfOptOptions options)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(options);
        Validate(source, options);

        var sourceRegion = new BmpRegion(source, 0, 0, source.Width - 1, source.Height - 1);
        var rows = _rowDetector.Find(sourceRegion, options.Threshold, options.MinimumRowInk)
                                .RemoveSmallDefects().WithComputedGaps();
        if (rows.Count == 0)
            return [CreateBlankPage(options)];

        var medianRowHeight = Math.Max(1, rows.MedianHeight);
        var medianXHeight = Math.Max(1, (int)Math.Round(medianRowHeight * 0.55));
        var scale = options.PreserveSourceScale
            ? 1.0
            : options.TargetXHeight > 0
                ? options.TargetXHeight / (double)medianXHeight
                : 1.0;
        scale = Math.Clamp(scale, options.MinimumScale, options.MaximumScale);

        var usableWidth = options.OutputWidth - options.MarginLeft - options.MarginRight;
        var usableHeight = options.OutputHeight - options.MarginTop - options.MarginBottom;
        var lineHeight = Math.Max(1, (int)Math.Round(medianRowHeight * scale * options.LineHeightMultiplier));
        var spaceWidth = Math.Max(1, (int)Math.Round(medianXHeight * scale * options.InterWordSpaceMultiplier));
        var paragraphGap = Math.Max(0, (int)Math.Round(lineHeight * options.ParagraphGapMultiplier));

        var blocks = _blockAnalyzer.Split(rows, options.VerticalBreakThreshold);
        var pages = new List<SKBitmap>();
        SKBitmap page = NewPage();
        SKCanvas canvas = new(page);
        var x = options.MarginLeft;
        var y = options.MarginTop;
        var lineHasWords = false;
        var lineHeightCurrent = lineHeight;

        void FlushLine()
        {
            if (!lineHasWords) return;
            y += lineHeightCurrent;
            x = options.MarginLeft;
            lineHasWords = false;
            lineHeightCurrent = lineHeight;
        }

        void NewOutputPage()
        {
            FlushLine();
            canvas.Flush();
            canvas.Dispose();
            pages.Add(page);
            page = NewPage();
            canvas = new SKCanvas(page);
            x = options.MarginLeft;
            y = options.MarginTop;
        }

        void EnsureVerticalRoom(int requiredHeight)
        {
            if (y + requiredHeight <= options.OutputHeight - options.MarginBottom) return;
            NewOutputPage();
        }

        for (var blockIndex = 0; blockIndex < blocks.Count; blockIndex++)
        {
            var block = blocks[blockIndex];
            var multiline = _multilineAnalyzer.Analyze(rows, block.FirstRow, block.LastRow);
            foreach (var lineLayout in multiline.Lines)
            {
                var row = rows[lineLayout.RowIndex];
                if (lineLayout.IsParagraphStart && lineLayout.RowIndex != block.FirstRow)
                {
                    FlushLine();
                    y += paragraphGap;
                    EnsureVerticalRoom(lineHeight);
                }

                var analysis = _gapAnalyzer.Analyze(sourceRegion, row, medianXHeight,
                    options.WordSpacing, options.Threshold);
                IReadOnlyList<WordSpan> words = analysis.Words.Count > 0
                    ? analysis.Words
                    : new[] { new WordSpan(row.C1, row.C2) };

                foreach (var word in words)
                {
                    var sourceWidth = word.Width;
                    var sourceHeight = row.Height;
                    var wordWidth = Math.Max(1, (int)Math.Round(sourceWidth * scale));
                    var wordHeight = Math.Max(1, (int)Math.Round(sourceHeight * scale));
                    var actualScale = scale;
                    if (wordWidth > usableWidth)
                    {
                        actualScale *= usableWidth / (double)wordWidth;
                        wordWidth = usableWidth;
                        wordHeight = Math.Max(1, (int)Math.Round(sourceHeight * actualScale));
                    }

                    var gapBefore = lineHasWords ? spaceWidth : 0;
                    if (lineHasWords && x + gapBefore + wordWidth > options.OutputWidth - options.MarginRight)
                        FlushLine();

                    EnsureVerticalRoom(Math.Max(lineHeight, wordHeight));
                    if (!lineHasWords)
                    {
                        lineHeightCurrent = Math.Max(lineHeight, wordHeight);
                    }
                    else
                    {
                        x += gapBefore;
                    }

                    var src = new SKRectI(word.C1, row.R1, word.C2 + 1, row.R2 + 1);
                    var dst = new SKRect(x, y + Math.Max(0, (lineHeightCurrent - wordHeight) / 2),
                        x + wordWidth, y + Math.Max(0, (lineHeightCurrent - wordHeight) / 2) + wordHeight);
                    canvas.DrawImage(SKImage.FromBitmap(source), src, dst, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.None));
                    x += wordWidth;
                    lineHasWords = true;
                }

                // A short final line marks a likely paragraph boundary. Centered and
                // right-aligned source lines are kept as independent visual lines;
                // their original horizontal alignment is not yet recreated.
                if (lineLayout.EndsParagraph || lineLayout.Justification != LineJustification.Left)
                {
                    FlushLine();
                    if (lineLayout.EndsParagraph && lineLayout.RowIndex != block.LastRow)
                    {
                        y += paragraphGap;
                        EnsureVerticalRoom(lineHeight);
                    }
                }
            }

            FlushLine();
            if (blockIndex < blocks.Count - 1)
            {
                y += paragraphGap;
                EnsureVerticalRoom(lineHeight);
            }
        }

        FlushLine();
        canvas.Flush();
        canvas.Dispose();
        pages.Add(page);
        return pages;

        SKBitmap NewPage()
        {
            var bitmap = new SKBitmap(new SKImageInfo(options.OutputWidth, options.OutputHeight,
                SKColorType.Rgba8888, SKAlphaType.Premul));
            using var pageCanvas = new SKCanvas(bitmap);
            pageCanvas.Clear(options.BackgroundColor);
            return bitmap;
        }
    }

    private static SKBitmap CreateBlankPage(K2PdfOptOptions options)
    {
        var bitmap = new SKBitmap(new SKImageInfo(options.OutputWidth, options.OutputHeight,
            SKColorType.Rgba8888, SKAlphaType.Premul));
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(options.BackgroundColor);
        return bitmap;
    }

    private static void Validate(SKBitmap source, K2PdfOptOptions options)
    {
        if (source.Width <= 0 || source.Height <= 0) throw new ArgumentException("Source bitmap is empty.", nameof(source));
        if (options.OutputWidth <= 0 || options.OutputHeight <= 0) throw new ArgumentOutOfRangeException(nameof(options));
        if (options.MarginLeft < 0 || options.MarginRight < 0 || options.MarginTop < 0 || options.MarginBottom < 0)
            throw new ArgumentOutOfRangeException(nameof(options), "Margins cannot be negative.");
        if (options.OutputWidth - options.MarginLeft - options.MarginRight <= 0 ||
            options.OutputHeight - options.MarginTop - options.MarginBottom <= 0)
            throw new ArgumentOutOfRangeException(nameof(options), "Margins leave no usable output area.");
        if (options.MinimumScale <= 0 || options.MaximumScale < options.MinimumScale)
            throw new ArgumentOutOfRangeException(nameof(options), "Scale range is invalid.");
        if (options.TargetXHeight < 0) throw new ArgumentOutOfRangeException(nameof(options));
    }
}
