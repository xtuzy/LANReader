# K2Reflow (C# / SkiaSharp)

基于 **k2pdfopt** 核心扫描版页面重排（Bitmap Reflow）算法思想实现的纯 C# 类库。专注于**位图输入 → 布局分析 → 词块重排 → 位图输出**，不包含 GUI、PDF 解析或 OCR 依赖。

## 核心算法流程

1. **图像预处理 (`GrayBitmap`)**
   - 将任意 `SKBitmap` 转换为 8-bit 灰度缓冲区（`Span<byte>` 零额外分配扫描）。
   - **自动纠偏 (`AutoStraighten`)**：通过水平投影方差最大化搜索倾斜角度（粗搜 + 精搜）并旋转校正。
   - **去竖线 (`EraseVerticalLines`)**：检测贯穿多行的垂直分割线并擦除，避免双栏分割线阻断分栏识别。
2. **递归区域与文本行切分 (`RegionDetector`)**
   - **自动裁边 (`AutoCropMargins`)**：紧致裁剪四周空白边距。
   - **递归 X-Y 切分 (`MaxColumns`)**：先沿垂直空白沟槽（`ColumnGapMinInches`）拆分左右栏；若存在跨栏标题，则按显著水平空白带分段后再递归分栏。
   - **文本行切分**：基于水平投影轮廓切分连续文本行，自动合并 `i/j` 顶两点或拼音声调等微碎片，并识别首行缩进/段尾短行以保留段落边界。
3. **词块切分与连字符处理 (`WordDetector`)**
   - 基于行内垂直投影分布，自适应计算字间距与词间距阈值，切分出独立的 `WordToken`。
   - **行尾连字符检测 (`DetectHyphens`)**：自动识别非段落末行右侧的 `-` 连字符并剥离，重排换行时无缝拼接。
4. **重排分页与渲染 (`PageReflower` & `PageRenderer`)**
   - 按目标屏幕尺寸（`OutputWidthPx`、`OutputHeightPx`）、缩放倍率（`Magnification` / `ExplicitScaleFactor`）流式换行。
   - 支持 `Left` / `Center` / `Right` / `Full`（两端对齐，自动跳过段落末行）及插图等比缩放（`FitTallFiguresToPage`）。
   - 支持生成类似 `k2pdfopt -sm` 的标注调试图（红框=栏区域，绿框=行/图，蓝框=词块）。

## 快速开始

```bash
# 运行单元测试
dotnet test

# 运行示例程序（生成合成双栏扫描页并输出重排结果到 ./reflow_output）
dotnet run --project samples/K2Reflow.Demo

# 或者指定自己的扫描页图片
dotnet run --project samples/K2Reflow.Demo -- /path/to/scanned_page.png
```

## 代码调用示例

```csharp
using K2Reflow;
using SkiaSharp;

using var source = SKBitmap.Decode("page_001.png");
var engine = new K2ReflowEngine();

var options = new ReflowOptions
{
    OutputWidthPx = 600,
    OutputHeightPx = 800,
    SourceDpi = 300f,
    OutputDpi = 167f,
    Magnification = 1.3f,
    MaxColumns = 2,
    Justification = TextJustification.Full,
    AutoStraighten = true,
    DetectHyphens = true
};

using var result = engine.ReflowPage(source, options);
for (int i = 0; i < result.OutputPages.Count; i++)
{
    using var img = SKImage.FromBitmap(result.OutputPages[i]);
    using var data = img.Encode(SKEncodedImageFormat.Png, 100);
    using var fs = File.OpenWrite($"out_{i + 1:D2}.png");
    data.SaveTo(fs);
}
```
