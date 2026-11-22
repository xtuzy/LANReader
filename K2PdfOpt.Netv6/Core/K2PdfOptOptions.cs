using SkiaSharp;

namespace K2PdfOpt.NETv6.Core;

/// <summary>Options for bitmap-only page reflow. Dimensions are output pixels.</summary>
public sealed class K2PdfOptOptions
{
    public int OutputWidth { get; set; } = 1200;
    public int OutputHeight { get; set; } = 1600;
    public int MarginLeft { get; set; } = 48;
    public int MarginRight { get; set; } = 48;
    public int MarginTop { get; set; } = 48;
    public int MarginBottom { get; set; } = 48;
    /// <summary>Vertical whitespace gap / median ordinary line gap used to split blocks.</summary>
    public double VerticalBreakThreshold { get; set; } = 2.5;
    /// <summary>Minimum ink pixels in a row before it is considered non-blank.</summary>
    public int MinimumRowInk { get; set; } = 1;
    /// <summary>White/black threshold. Pixels with luminance below this are foreground.</summary>
    public byte Threshold { get; set; } = 190;
    public bool DetectColumns { get; set; } = true;
    /// <summary>Negative enables automatic word-gap detection; non-negative is a fixed x-height multiplier.</summary>
    public double WordSpacing { get; set; } = -1;
    public bool PreserveSourceScale { get; set; }
    /// <summary>Desired lowercase x-height in output pixels. Set to zero to use source scale.</summary>
    public int TargetXHeight { get; set; } = 28;
    public double MinimumScale { get; set; } = 0.35;
    public double MaximumScale { get; set; } = 3.0;
    public double LineHeightMultiplier { get; set; } = 1.55;
    public double InterWordSpaceMultiplier { get; set; } = 0.32;
    public double ParagraphGapMultiplier { get; set; } = 0.65;
    public SKColor BackgroundColor { get; set; } = SKColors.White;
}
