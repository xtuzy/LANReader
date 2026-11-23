using SkiaSharp;

namespace K2Reflow;

/// <summary>
/// 文本对齐方式（对应 k2pdfopt 的 -j 选项）。
/// </summary>
public enum TextJustification
{
    /// <summary>自动保持原文档对齐方式。</summary>
    Auto = -1,
    /// <summary>左对齐。</summary>
    Left = 0,
    /// <summary>居中对齐。</summary>
    Center = 1,
    /// <summary>右对齐。</summary>
    Right = 2,
    /// <summary>两端对齐（非段落末行自动拉伸词间距）。</summary>
    Full = 3
}

/// <summary>
/// 扫描版页面重排的核心参数配置（映射 k2pdfopt 核心算法参数）。
/// </summary>
public sealed class ReflowOptions
{
    // --- 输出设备尺寸与缩放 ---
    /// <summary>输出页面宽度（像素）。默认 600（Kindle 典型宽度）。</summary>
    public int OutputWidthPx { get; set; } = 600;

    /// <summary>输出页面高度（像素）。默认 800（Kindle 典型高度）。</summary>
    public int OutputHeightPx { get; set; } = 800;

    /// <summary>输入源图像 DPI（用于物理尺寸换算，默认 300）。</summary>
    public float SourceDpi { get; set; } = 300f;

    /// <summary>输出目标设备 DPI（默认 167）。</summary>
    public float OutputDpi { get; set; } = 167f;

    /// <summary>
    /// 额外文本放大倍率（默认 1.0）。
    /// 实际缩放比例 = (OutputDpi / SourceDpi) * Magnification * 2.0f（或直接由 Magnification 控制）。
    /// 若设置 ExplicitScaleFactor &gt; 0，则直接使用该精确缩放比例。
    /// </summary>
    public float Magnification { get; set; } = 1.0f;

    /// <summary>显式指定缩放比例（&gt; 0 时覆盖 SourceDpi/OutputDpi 计算）。</summary>
    public float ExplicitScaleFactor { get; set; } = 0f;

    // --- 输出页边距（像素）---
    public int OutputMarginLeftPx { get; set; } = 16;
    public int OutputMarginRightPx { get; set; } = 16;
    public int OutputMarginTopPx { get; set; } = 16;
    public int OutputMarginBottomPx { get; set; } = 16;

    // --- 源页面预处理 ---
    /// <summary>灰度像素被视为“白色背景”的阈值（0..255，默认 235）。低于此值视为有效墨迹。</summary>
    public byte WhiteThreshold { get; set; } = 235;

    /// <summary>是否自动裁剪源页面四周空白边距（对应 -ac）。</summary>
    public bool AutoCropMargins { get; set; } = true;

    /// <summary>是否自动纠偏倾斜的扫描页面（对应 -as）。</summary>
    public bool AutoStraighten { get; set; } = true;

    /// <summary>自动纠偏最大允许角度（度，默认 4.0°）。</summary>
    public double MaxStraightenDegrees { get; set; } = 4.0;

    /// <summary>是否检测并擦除贯穿多行的垂直分割线（对应 -evl，防止双栏分割线阻断切分）。</summary>
    public bool EraseVerticalLines { get; set; } = true;

    /// <summary>对比度增强系数（1.0 为不变，推荐 1.15~1.4 提升扫描字迹清晰度）。</summary>
    public float Contrast { get; set; } = 1.15f;

    /// <summary>Gamma 校正（1.0 为不变，&lt;1 变暗加粗字迹，推荐 0.9）。</summary>
    public float Gamma { get; set; } = 1.0f;

    // --- 分栏与区域切分（对应 -col, -cg, -ch）---
    /// <summary>最大分栏数（对应 -col，默认 2；设为 1 可禁用多栏切分）。</summary>
    public int MaxColumns { get; set; } = 2;

    /// <summary>判定分栏所需的最小垂直空白沟槽宽度（英寸，对应 -cg，默认 0.1 英寸）。</summary>
    public float ColumnGapMinInches { get; set; } = 0.10f;

    /// <summary>分栏空白沟槽必须跨越当前区域高度的最小比例（对应 -ch，默认 0.5）。</summary>
    public float ColumnHeightMinRatio { get; set; } = 0.50f;

    // --- 文本行切分（对应 -gtr, -rsf）---
    /// <summary>
    /// 行间空白判定阈值（允许每行中最多占行宽该比例的噪点像素仍视为空白行，对应 -gtr，默认 0.006）。
    /// </summary>
    public float RowGapThreshold { get; set; } = 0.006f;

    /// <summary>最小有效文本行高度（像素，默认 4，过小的碎片会尝试合并到相邻行或丢弃）。</summary>
    public int MinRowHeightPx { get; set; } = 4;

    // --- 单词切分与重排换行（对应 -wrap, -gtw, -ws, -ls, -hy, -j）---
    /// <summary>是否启用文本自动换行重排（对应 -wrap，默认 true）。</summary>
    public bool WrapText { get; set; } = true;

    /// <summary>
    /// 单词间距判定阈值：允许列投影中最多占行高该比例的噪点仍视为单词间隔（对应 -gtw，默认 0.0015）。
    /// </summary>
    public float WordGapThreshold { get; set; } = 0.0015f;

    /// <summary>输出单词间标准空格宽度系数（相对于当前行高，默认 0.32）。</summary>
    public float WordSpacingRatio { get; set; } = 0.32f;

    /// <summary>输出行距倍数（相对于当前行高，对应 -ls，默认 1.35）。</summary>
    public float LineSpacingFactor { get; set; } = 1.35f;

    /// <summary>段落额外垂直间距倍数（相对于标准行高，默认 0.45）。</summary>
    public float ParagraphSpacingFactor { get; set; } = 0.45f;

    /// <summary>是否检测并移除行尾连字符（对应 -hy，默认 true）。</summary>
    public bool DetectHyphens { get; set; } = true;

    /// <summary>正文对齐方式（对应 -j）。</summary>
    public TextJustification Justification { get; set; } = TextJustification.Full;

    // --- 插图与大型公式处理（对应 -jf, -f2p）---
    /// <summary>被视为“插图/大图区域”的最小高度（英寸，对应 -jf，默认 0.75 英寸）。</summary>
    public float FigureMinHeightInches { get; set; } = 0.75f;

    /// <summary>插图对齐方式（默认居中）。</summary>
    public TextJustification FigureJustification { get; set; } = TextJustification.Center;

    /// <summary>当插图超出输出页面可用宽高时，是否等比缩放以适应页面（对应 -f2p）。</summary>
    public bool FitTallFiguresToPage { get; set; } = true;

    // --- 多页与调试 ---
    /// <summary>当批量处理多个源页面时，是否在每个源页面结束后强制换页（对应 -bp）。</summary>
    public bool BreakAfterSourcePage { get; set; } = false;

    /// <summary>是否生成带区域/行/词标注框的源页面调试图（对应 -sm）。</summary>
    public bool GenerateMarkedSource { get; set; } = false;

    /// <summary>输出图像背景色（默认纯白）。</summary>
    public SKColor BackgroundColor { get; set; } = SKColors.White;

    internal int ContentWidthPx => Math.Max(32, OutputWidthPx - OutputMarginLeftPx - OutputMarginRightPx);
    internal int ContentHeightPx => Math.Max(32, OutputHeightPx - OutputMarginTopPx - OutputMarginBottomPx);

    internal float EffectiveScaleFactor =>
        ExplicitScaleFactor > 0f
            ? ExplicitScaleFactor
            : (OutputDpi / Math.Max(1f, SourceDpi)) * Magnification;
}

/// <summary>
/// 页面重排结果，包含生成的输出页面图像及可选的源页面标注图。
/// </summary>
public sealed class ReflowResult : IDisposable
{
    public IReadOnlyList<SKBitmap> OutputPages { get; }
    public SKBitmap? MarkedSourceBitmap { get; }
    public double DetectedSkewDegrees { get; }
    public int DetectedRegionCount { get; }
    public int DetectedRowCount { get; }
    public int DetectedWordCount { get; }

    public ReflowResult(
        IReadOnlyList<SKBitmap> outputPages,
        SKBitmap? markedSourceBitmap,
        double detectedSkewDegrees,
        int detectedRegionCount,
        int detectedRowCount,
        int detectedWordCount)
    {
        OutputPages = outputPages;
        MarkedSourceBitmap = markedSourceBitmap;
        DetectedSkewDegrees = detectedSkewDegrees;
        DetectedRegionCount = detectedRegionCount;
        DetectedRowCount = detectedRowCount;
        DetectedWordCount = detectedWordCount;
    }

    public void Dispose()
    {
        foreach (var page in OutputPages)
        {
            page.Dispose();
        }
        MarkedSourceBitmap?.Dispose();
    }
}
