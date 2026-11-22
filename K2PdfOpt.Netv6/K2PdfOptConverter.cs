using SkiaSharp;
using K2PdfOpt.NETv6.Analysis;
using K2PdfOpt.NETv6.Layout;
using K2PdfOpt.NETv6.Core;

namespace K2PdfOpt.NETv6;

/// <summary>Bitmap-only K2pdfopt-style processing entry point.</summary>
public sealed class K2PdfOptConverter
{
    private readonly PageAnalyzer _analyzer = new();
    private readonly BitmapReflow _reflow = new();
    private readonly TextRowDetector _textRowDetector = new();
    private readonly RegionBreakAnalyzer _regionBreakAnalyzer = new();
    private readonly WordGapAnalyzer _wordGapAnalyzer = new();
    private readonly MultilineLayoutAnalyzer _multilineLayoutAnalyzer = new();
    private readonly WordWrapComposer _wordWrapComposer = new();

    public SKBitmap Convert(SKBitmap source, K2PdfOptOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        options ??= new K2PdfOptOptions();
        Validate(options);
        var pages = _wordWrapComposer.ComposePages(source, options);
        var first = pages[0];
        for (var i = 1; i < pages.Count; i++) pages[i].Dispose();
        return first;
    }

    /// <summary>Reflows a scanned bitmap into one or more output pages. Caller owns every returned bitmap.</summary>
    public IReadOnlyList<SKBitmap> ConvertPages(SKBitmap source, K2PdfOptOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        options ??= new K2PdfOptOptions();
        Validate(options);
        return _wordWrapComposer.ComposePages(source, options);
    }

    /// <summary>Runs the dedicated text-row detector over the whole bitmap or a supplied region.</summary>
    public TextRows AnalyzeTextRows(SKBitmap source, K2PdfOptOptions? options = null, PixelRegion? region = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        options ??= new K2PdfOptOptions();
        Validate(options);
        var bounds = region ?? new PixelRegion(0, 0, source.Width - 1, source.Height - 1);
        var bmpRegion = new BmpRegion(source, bounds.Left, bounds.Top, bounds.Right, bounds.Bottom);
        return _textRowDetector.Find(bmpRegion, options.Threshold, options.MinimumRowInk);
    }

    /// <summary>Analyzes intra-row whitespace and returns candidate word spans.</summary>
    public WordGapAnalysis AnalyzeWordGaps(SKBitmap source, TextRow row,
        K2PdfOptOptions? options = null, int? xHeight = null, PixelRegion? region = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(row);
        options ??= new K2PdfOptOptions();
        Validate(options);
        var bounds = region ?? new PixelRegion(0, 0, source.Width - 1, source.Height - 1);
        var bmpRegion = new BmpRegion(source, bounds.Left, bounds.Top, bounds.Right, bounds.Bottom);
        var estimatedXHeight = xHeight ?? Math.Max(1, (int)Math.Round(row.Height * 0.55));
        return _wordGapAnalyzer.Analyze(bmpRegion, row, estimatedXHeight, options.WordSpacing, options.Threshold);
    }

    /// <summary>Splits detected rows into paragraphs/blocks using large vertical gaps.</summary>
    public IReadOnlyList<TextBlock> AnalyzeTextBlocks(TextRows rows, double? verticalBreakThreshold = null)
        => _regionBreakAnalyzer.Split(rows, verticalBreakThreshold ?? 2.5);

    /// <summary>Estimates line justification, indentation and probable paragraph endings.</summary>
    public MultilineLayoutAnalysis AnalyzeMultilineLayout(TextRows rows, int firstRow = 0, int? lastRow = null)
        => _multilineLayoutAnalyzer.Analyze(rows, firstRow, lastRow);

    public PageAnalysis Analyze(SKBitmap source, K2PdfOptOptions? options = null)
    {
        options ??= new K2PdfOptOptions();
        Validate(options);
        return _analyzer.Analyze(source, options);
    }

    private static void Validate(K2PdfOptOptions o)
    {
        if (o.OutputWidth <= 0 || o.OutputHeight <= 0) throw new ArgumentOutOfRangeException(nameof(o), "Output dimensions must be positive.");
        if (o.MarginLeft < 0 || o.MarginRight < 0 || o.MarginTop < 0 || o.MarginBottom < 0) throw new ArgumentOutOfRangeException(nameof(o), "Margins cannot be negative.");
        if (o.Threshold is < 1 or > 254) throw new ArgumentOutOfRangeException(nameof(o), "Threshold must be between 1 and 254.");
        if (o.TargetXHeight < 0 || o.MinimumScale <= 0 || o.MaximumScale < o.MinimumScale)
            throw new ArgumentOutOfRangeException(nameof(o), "Invalid output text scale settings.");
    }
}
