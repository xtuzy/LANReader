# K2PdfOpt.NET — bitmap-only k2pdfopt migration

Target: .NET 10 / SkiaSharp 3.119.1.

This library accepts an already-rendered scanned page (`SKBitmap`) and returns reflowed bitmap pages. It deliberately does **not** read or write PDF files; PDFium in the host application remains responsible for rasterization and final PDF creation.

## Current implementation

- `BmpRegion`, `TextRow`, `TextRows`: bitmap-region and detected text-row models.
- `TextRowDetector`: row projection and contiguous ink-band detection, with conservative tiny-defect filtering.
- `RegionBreakAnalyzer`: splits detected rows at unusually large vertical gaps.
- `WordGapAnalyzer`: measures intra-row whitespace and estimates word boundaries.
- `MultilineLayoutAnalyzer`: estimates line justification, paragraph indentation, short final lines, line advance and x-height.
- `WordWrapComposer`: crops word images from the source bitmap, scales and composes them into output lines/pages; it now uses paragraph/line-layout estimates to avoid joining likely separate paragraphs and centered/right-aligned lines.
- `PageAnalyzer` and `BitmapReflow`: initial page analysis and simpler line-band composition APIs.

## Basic usage

```csharp
var converter = new K2PdfOptConverter();
var rows = converter.AnalyzeTextRows(source);
var blocks = converter.AnalyzeTextBlocks(rows);
var layout = converter.AnalyzeMultilineLayout(rows);

var options = new K2PdfOptOptions
{
    OutputWidth = 1200,
    OutputHeight = 1600,
    TargetXHeight = 28,
    MarginLeft = 48,
    MarginRight = 48
};

// Caller owns and must dispose every returned SKBitmap.
var pages = converter.ConvertPages(source, options);
foreach (var page in pages)
    page.Dispose();
```

`Convert` returns only the first output page and disposes the remaining pages. Prefer `ConvertPages` when a source page can reflow to multiple pages.

## Migration status — incremental, not yet parity

The reference baseline is k2pdfopt v2.55. This is an incremental C# port, not yet a faithful replacement. The current implementation covers a subset of the bitmap-analysis and word-composition pipeline. In particular:

- Text-row detection does not yet reproduce the complete adaptive-aperture, double/triple-row recovery and defect-correction logic.
- `MultilineLayoutAnalyzer` uses geometric estimates (stable left/right/center edges, median width, line advance and row height). It is not a line-for-line port of the original `multiline_params_calculate` and does not yet reproduce all original font-height/baseline metrics or justification confidence rules.
- Short-line and indentation decisions are heuristics and can misclassify lists, tables, headings, captions and justified text.
- Multi-column segmentation and reading order are not implemented in the composer.
- Hyphen joining, original full-justification policy, exact `wrapbmp_add` / `wrapbmp_flush` behavior, and original output-page sizing/scaling policies remain incomplete.
- There are no golden-image tests against the v2.55 executable yet. Validate with representative scans before using this for a library-wide conversion.

The upstream project is licensed under GNU AGPL-3.0-or-later. A port derived from its source must preserve applicable notices and comply with the license terms. Review the license and deployment model before integrating or distributing this library.

## Next migration targets

1. Port original `TEXTROW` measurements: baseline, lowercase/capital height, row type and refined row spacing.
2. Port column detection, region splitting and reading order.
3. Port the exact line/word wrap and output-page composition behavior.
4. Build golden-image regression tests against k2pdfopt 2.55.
