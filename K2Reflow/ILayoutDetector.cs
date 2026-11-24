using SkiaSharp;

namespace K2Reflow;

/// <summary>
/// 页面布局与词块检测器抽象接口。
/// 可替换为投影算法、Tesseract 布局分析、PaddleOCR/DBNet 或 Windows.Media.Ocr 等外部检测引擎。
/// </summary>
public interface ILayoutDetector
{
    /// <summary>
    /// 从预处理（已纠偏）后的源页面位图中提取分栏区域、文本行（或插图）及词块边界框。
    /// </summary>
    List<PageRegion> Detect(SKBitmap preparedPage, ReflowOptions options);
}

/// <summary>
/// 默认的纯像素投影布局检测器（零外部模型依赖，适合纯文本或简单版面）。
/// </summary>
public sealed class ProjectionLayoutDetector : ILayoutDetector
{
    public List<PageRegion> Detect(SKBitmap preparedPage, ReflowOptions options)
    {
        var gray = GrayBitmap.FromSKBitmap(preparedPage);
        if (options.EraseVerticalLines)
        {
            gray.EraseVerticalLines(options.WhiteThreshold);
        }

        var regions = RegionDetector.DetectRegions(gray, options);
        WordDetector.DetectWords(gray, regions, options);
        return regions;
    }
}
