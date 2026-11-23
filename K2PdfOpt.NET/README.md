# K2PdfOpt.NET — Python reference pipeline converted to C#

This project converts the **existing K2PdfOpt.Python reference implementation** into a .NET 10 console project. It accepts a rendered page image and emits one or more reflowed page images. It does not open or write PDF files; pass it an image rendered by PDFium or another renderer.

The source layout intentionally mirrors the Python package. Types from `model.py` are kept together in `K2PdfOpt/Core/model.cs`; `bmpregion.py`, `multiline.py`, and `reflow.py` are similarly kept as one C# file each. Image and binary operations not supplied by the basic C# runtime are implemented under `K2PdfOpt/Utils` using SkiaSharp plus local binary morphology/connected-component code.

## Build

```powershell
dotnet restore
dotnet build -c Release
```

## Run

```powershell
dotnet run -c Release -- .\testdata\chinese_scan_page.png --out .\result --width 1200 --height 1600 --margin 64 --xheight 30 --threshold 180 --dpi 200

# Only run the bmpregion TEXTROW diagnostic pipeline
dotnet run -c Release -- .\testdata\chinese_scan_page.png --analyze-rows --out .\row_diagnostics --dpi 200
```

Or use the published executable with the same arguments.

## Output

- `02_clean_text_mask.png` — binary text mask after ruling-line/noise suppression.
- `03_detected_lines.png` — detected line bounding boxes.
- `04_reflowed_page.png` — first output page (stable name).
- `04_reflowed_page_NNN.png` — all output pages.
- `05_reflow_report.json` — line boxes, units, placements, scale and layout metrics.

## Use directly from LANReader / PDFium

The main API accepts an existing `SKBitmap`; no temporary PNG is required:

```csharp
using K2PdfOpt.Layout;
using SkiaSharp;

using SKBitmap renderedPage = /* your PDFium-rendered page */;
ReflowReport report = ReflowPage.Run(
    renderedPage,
    outputDir: "reflow_output",
    outputWidth: 1200,
    outputHeight: 1600,
    margin: 64,
    targetXHeight: 30,
    threshold: 180,
    dpi: 200);

// report.OutputPages contains all generated page-image paths.
```

For row-analysis diagnostics only:

```csharp
using K2PdfOpt.Analysis;
var diagnostics = RowAnalysisRunner.Run(renderedPage, "row_diagnostics", dpi: 200);
```

## Project structure

```text
K2PdfOpt.NET/
├── Program.cs
├── K2PdfOpt.NET.csproj
├── K2PdfOpt/
│   ├── Core/model.cs
│   ├── Analysis/bmpregion.cs
│   ├── Analysis/multiline.cs
│   ├── Layout/reflow.cs
│   └── Utils/
│       ├── ImageUtils.cs
│       └── BinaryImageUtils.cs
└── testdata/chinese_scan_page.png
```

## Conversion notes

- Python `numpy` 2D arrays are represented by `byte[,]` grayscale/binary buffers. Coordinates remain inclusive, and arrays are indexed `[y, x]`.
- Python `dataclass` models are represented as C# classes in the same `model.cs` file.
- Python/OpenCV morphology and connected-component functions are implemented in `BinaryImageUtils.cs`; image decode/encode/crop/resize/overlay operations use SkiaSharp.
- The C# implementation preserves the current Python pipeline's behavior and limitations. It is **not** a completed faithful port of upstream k2pdfopt v2.55. In particular, the Python reference itself marks full TEXTROW double-row/small-row handling, exact word-boundary detection, WRAPBMP behavior, multi-column recursion, and source mapping as incomplete or approximate.

## Important validation status

The source was translated and statically reviewed, and the uploaded Chinese regression image is included. This execution environment has no `dotnet`, `csc`, or Mono compiler, so I could not run `dotnet build` or execute the C# program here. Do not interpret the prior Python test results as C# build/test results. Run the commands above locally; if a compiler error appears, send the complete output and I can correct it.

## Licensing

This project is based on the previously supplied Python implementation, which was developed against the public k2pdfopt v2.55 source structure. Review the upstream AGPL-3.0 license and any applicable obligations before distributing or integrating derivative code.


## 修正：检测框绘制坐标

`ImageUtils.SaveOverlay` 使用 `SKRect(left, top, right, bottom)` 绘制矩形。
不要把右下角坐标传给 `SKCanvas.DrawRect(float x, float y, float width, float height, ...)`，
因为该重载的第三、第四个参数是宽高。已改为显式构造 `SKRect`。

## Baseline-aware reflow and paragraph handling

The current C# reflow pipeline now:

- does not delete long horizontal strokes during glyph segmentation (this previously removed the Chinese character `一` and horizontal strokes in other characters);
- writes `04_segmented_units.png`, drawing a green rectangle around each extracted image unit so the segmentation can be inspected before judging the final reflow;
- estimates a source-row baseline and stores it in `TextRow.RowBase` / `LineMetrics.Baseline`;
- stores each unit's signed offset from its source-row baseline. Negative offsets are intentional for punctuation below the baseline (for example `，`);
- places all units on a newly composed output row against a shared destination baseline, preserving each unit's above/below-baseline offset;
- detects paragraph starts from indentation, centered lines, and unusually large vertical gaps;
- flushes after short final lines and centered headings, avoiding concatenation of distinct paragraphs;
- applies first-line paragraph indentation only to the first visual line; wrapped continuation lines return to the body margin.

The segmentation remains projection-based and image-only. It does not recognize Unicode characters, and touching glyphs may still be grouped together. The paragraph and baseline estimators are practical image heuristics, not byte-for-byte translations of upstream k2pdfopt. Inspect `04_segmented_units.png`, `03_detected_lines.png`, and `05_reflow_report.json` for each source page.


## Reflow quality and vertical alignment update

- Glyph crops now include a 2-source-pixel grayscale safety border around the threshold-derived ink box. This preserves faint antialiased edge pixels.
- `ImageUtils.Resize(..., cubic: true)` now performs Catmull-Rom cubic reconstruction; the previous implementation ignored the `cubic` flag and always used linear sampling.
- Reflow preserves each crop’s top position relative to its source row top (`TopOffset`), rather than aligning each crop by its own bottom edge. For continuation rows, the first glyph baseline is matched to the previous source row’s final glyph baseline; paragraph starts reset this seam alignment. This preserves short horizontal marks such as `一` and em-dashes at their actual vertical positions.
- The output row advance remains based on the measured median source baseline pitch / row pitch.

The glyph segmenter is still projection-based. The padding and bottom-anchor changes improve raster preservation and vertical placement but do not make the segmenter a semantic Chinese OCR engine.


## Character-group seam alignment

Continuation-row alignment uses up to five full-height glyphs at the previous row's end and up to five at the next row's start. Short glyphs (punctuation, 一 and em-dashes) are excluded using relative glyph height. The median of per-glyph local baseline estimates is used on each side; their difference is applied as the seam translation. Paragraph boundaries reset the seam reference. The report includes selected glyph indices, baseline offsets and seam shift. If a side has no reliable full-height glyphs, matching is skipped rather than trusting punctuation or a horizontal stroke.


## Transparent scanned PNG input

Image loading composites RGBA images onto a white page before grayscale conversion.
This is important for PNGs where RGB is black everywhere and the alpha channel stores
the actual ink coverage (transparent paper, partially transparent antialiased glyphs).
Without this step, an RGB-only grayscale conversion incorrectly interprets the whole
page as black and row detection reports no useful text rows.


## Geometry-only CJK / Latin layout analysis

The project now adds `TextLayoutAnalyzer` in `K2PdfOpt/Analysis/multiline.cs`. It does not
recognize characters or use OCR. It estimates layout type from glyph-box width/height
variation, square-cell regularity, relative gaps, short-glyph frequency, and baseline
residuals. It reports `Unknown`, `Cjk`, `Latin`, or `Mixed`, with diagnostic scores and
per-gap labels in `05_reflow_report.json`.

This is deliberately an addition to, not a claim of reproducing, upstream k2pdfopt.
k2pdfopt 2.55 does not perform language classification. It uses `lcheight` as a
normalization reference for `textwords_add_word_gaps()` and passes detected word regions
to `wrapbmp_add()`. Our geometry classifier is used only to decide whether a continuation
row should receive a small synthetic word gap: CJK gets none; confidently Latin lines get
a conservative x-height-relative gap; hyphen-like line endings suppress that inserted gap.
Mixed/uncertain lines are conservative and only get a gap when the line exhibits actual
wide-gap evidence. Inspect `TextLayoutAnalyses` and per-unit `line_layout_type` in the
JSON report before tuning thresholds for a particular scan collection.


## Local CJK / Latin run and gap analysis

The layout analysis now keeps whole-row scores only as diagnostics and performs a
second, local pass over neighbouring glyph boxes:

- each glyph receives a smoothed geometry label (`Cjk`, `Latin`, `Punctuation`, or
  `Unknown`) based on a five-glyph neighbourhood of width/height ratios;
- consecutive labels are grouped into `Runs` with source glyph index ranges and
  geometry statistics;
- each inter-glyph gap is classified independently. CJK-to-CJK gaps are never
  converted into synthetic word spaces; a sufficiently large gap between locally
  Latin-labelled glyphs is labelled `Word`; mixed/uncertain boundaries remain
  `Ambiguous` and preserve their measured source spacing;
- line-join spacing now consults the last non-punctuation run of the previous row and
  the first non-punctuation run of the next row, instead of requiring both entire rows
  to be classified `Latin`. A hyphen-like trailing mark still suppresses added space.

`05_reflow_report.json` now includes `TextLayoutAnalyses[].Runs` and each gap's
`LeftRunKind`, `RightRunKind`, and `DecisionReason`. This remains a geometry heuristic:
visual boxes cannot reliably distinguish every Latin letter from every CJK glyph,
and a projection-based connected region can contain multiple touching letters.
The analysis intentionally preserves ambiguous spacing rather than inventing a
space at uncertain mixed-script boundaries.


## Word-token reflow update

The reflow stage now distinguishes source glyph segmentation from output wrapping units:

- `04_segmented_units.png` shows individual source glyph/component crops.
- `04_word_tokens.png` shows the composed output tokens.
- Latin-like glyph runs are assembled into word tokens using the original, unpadded ink-box gaps. The 2-pixel grayscale crop padding is never used to decide whether a word boundary exists.
- A Latin word is pasted and wrapped as one bitmap token, so normal line wrapping cannot split `paratroopers` into `paratroo` / `pers`.
- CJK glyphs remain independently wrappable, while punctuation is attached to its preceding token. Script transitions such as `GDP增长` form token boundaries without automatically inserting a space.
- If a Latin token is wider than the entire output line, the current fallback scales that token to fit rather than arbitrarily breaking it.
- `05_reflow_report.json` records `SourceGlyphCount`, `WordTokenCount`, token kind, glyph count, and source glyph index range.

This is an image-geometry heuristic, not OCR. It cannot reconstruct missing spaces if the source image contains no measurable gap and local glyph geometry is inconclusive. Cross-source-line Latin continuation uses a conservative estimated word gap. Discretionary hyphenation and the exact upstream `textwords_add_word_gaps()` / `WRAPBMP` algorithms are still not a byte-for-byte port.
