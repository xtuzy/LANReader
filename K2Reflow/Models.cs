namespace K2Reflow;

/// <summary>
/// 轻量级整数矩形，表示源图像或目标页面上的像素区域。
/// </summary>
public readonly record struct RectI(int X, int Y, int Width, int Height)
{
    public int Right => X + Width;
    public int Bottom => Y + Height;
    public bool IsEmpty => Width <= 0 || Height <= 0;

    public static RectI FromLTRB(int left, int top, int right, int bottom) =>
        new(left, top, Math.Max(0, right - left), Math.Max(0, bottom - top));
}

/// <summary>
/// 源页面切分出的逻辑区域（如单栏或双栏中的一栏）。
/// </summary>
public sealed class PageRegion
{
    public RectI Bounds { get; }
    public List<TextRow> Rows { get; } = [];

    public PageRegion(RectI bounds)
    {
        Bounds = bounds;
    }
}

/// <summary>
/// 区域内检测到的水平行（文本行或大型插图/公式区域）。
/// </summary>
public sealed class TextRow
{
    public RectI Bounds { get; set; }
    public bool IsFigure { get; set; }
    public bool IsParagraphStart { get; set; }
    public bool IsParagraphEnd { get; set; }
    public List<WordToken> Words { get; } = [];

    public TextRow(RectI bounds, bool isFigure = false)
    {
        Bounds = bounds;
        IsFigure = isFigure;
    }
}

/// <summary>
/// 文本行内切分出的单个词或单字块（非换行模式下为整行/整图块）。
/// </summary>
public sealed class WordToken
{
    public RectI SourceRect { get; set; }
    /// <summary>相对于所在文本行顶部的垂直偏移，用于保持上下标及基线对齐。</summary>
    public int TopOffsetInRow { get; set; }
    /// <summary>所在源文本行的参考高度。</summary>
    public int RowHeight { get; set; }
    /// <summary>与同行前一个词块之间的原始水平间距占行高的比例（用于区分中文紧邻字距与英文词空格）。</summary>
    public float GapBeforeRatio { get; set; }
    public bool IsFigure { get; set; }
    public bool StartsParagraph { get; set; }
    public bool EndsParagraph { get; set; }
    public bool HasTrailingHyphen { get; set; }

    /// <summary>实际用于裁剪绘制的源矩形。</summary>
    public RectI EffectiveSourceRect => SourceRect;
}

/// <summary>
/// 输出页面上的单个位图贴片指令（源矩形 -> 目标矩形）。
/// </summary>
internal sealed class OutputPlacement
{
    public required int SourcePageIndex { get; init; }
    public required RectI SourceRect { get; init; }
    public required float DestX { get; init; }
    public required float DestY { get; init; }
    public required float DestWidth { get; init; }
    public required float DestHeight { get; init; }
}

/// <summary>
/// 输出页面的一行排版结果。
/// </summary>
internal sealed class OutputLine
{
    public List<OutputPlacement> Placements { get; } = [];
    public float ContentWidth { get; set; }
    public float Height { get; set; }
    public bool IsFigureLine { get; set; }
    public bool EndsParagraph { get; set; }
}

/// <summary>
/// 单张输出页面的排版布局。
/// </summary>
internal sealed class ReflowedPageLayout
{
    public List<OutputPlacement> Placements { get; } = [];
}
