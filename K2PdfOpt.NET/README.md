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
