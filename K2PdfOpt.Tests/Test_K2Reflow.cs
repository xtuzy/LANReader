using K2Reflow;
using K2Reflow.Tesseract;
using SkiaSharp;

namespace K2Reflow.Tests;

[TestClass]
public sealed class Test_K2Reflow
{
    [TestMethod]
    public void ReflowPage_TwoColumnsWithVerticalDivider_SplitsAndReflows()
    {
        using var bmp = new SKBitmap(1000, 1200, SKColorType.Bgra8888, SKAlphaType.Premul);
        using (var canvas = new SKCanvas(bmp))
        {
            canvas.Clear(SKColors.White);
            using var paint = new SKPaint { Color = SKColors.Black, TextSize = 24, IsAntialias = true };
            using var divider = new SKPaint { Color = SKColors.Black, StrokeWidth = 2 };

            canvas.DrawLine(500, 100, 500, 1100, divider);

            for (int i = 0; i < 8; i++)
            {
                canvas.DrawText($"Left column word{i} alpha beta", 60, 150 + i * 44, paint);
                canvas.DrawText($"Right column word{i} gamma delta", 540, 150 + i * 44, paint);
            }
        }

        var engine = new K2ReflowEngine();
        var options = new ReflowOptions
        {
            OutputWidthPx = 400,
            OutputHeightPx = 600,
            ExplicitScaleFactor = 1.0f,
            MaxColumns = 2,
            EraseVerticalLines = true,
            GenerateMarkedSource = true
        };

        using var result = engine.ReflowPage(bmp, options);

        Assert.IsTrue(result.DetectedRegionCount >= 2);
        Assert.IsTrue(result.DetectedRowCount >= 16);
        Assert.IsTrue(result.DetectedWordCount >= 32);
        Assert.IsNotEmpty(result.OutputPages);
        Assert.IsNotNull(result.MarkedSourceBitmap);
    }

    [TestMethod]
    public void ReflowPage_TiltedPage_DetectsSkewAndStraightens()
    {
        using var bmp = new SKBitmap(800, 600, SKColorType.Bgra8888, SKAlphaType.Premul);
        using (var canvas = new SKCanvas(bmp))
        {
            canvas.Clear(SKColors.White);
            canvas.RotateDegrees(2.0f, 400, 300);
            using var paint = new SKPaint { Color = SKColors.Black, TextSize = 26, IsAntialias = true };
            for (int i = 0; i < 6; i++)
            {
                canvas.DrawText("Straighten tilted scanned text line sample", 80, 140 + i * 50, paint);
            }
        }

        var engine = new K2ReflowEngine();
        using var result = engine.ReflowPage(bmp, new ReflowOptions
        {
            AutoStraighten = true,
            MaxStraightenDegrees = 4.0
        });

        Assert.IsTrue(Math.Abs(result.DetectedSkewDegrees) > 0.5);
        Assert.IsNotEmpty(result.OutputPages);
    }

    [TestMethod]
    public void ReflowPage_TallFigure_ScalesToFitOutputPage()
    {
        using var bmp = new SKBitmap(1000, 1200, SKColorType.Bgra8888, SKAlphaType.Premul);
        using (var canvas = new SKCanvas(bmp))
        {
            canvas.Clear(SKColors.White);
            using var paint = new SKPaint { Color = SKColors.Black, Style = SKPaintStyle.Stroke, StrokeWidth = 6 };
            canvas.DrawRect(100, 150, 800, 700, paint);
        }

        var engine = new K2ReflowEngine();
        using var result = engine.ReflowPage(bmp, new ReflowOptions
        {
            OutputWidthPx = 400,
            OutputHeightPx = 500,
            ExplicitScaleFactor = 1.0f,
            FitTallFiguresToPage = true
        });

        Assert.ContainsSingle(result.OutputPages);
        Assert.AreEqual(400, result.OutputPages[0].Width);
        Assert.AreEqual(500, result.OutputPages[0].Height);
    }

    static string[] GetTestFiles()
    {
        var folderPath = "Resources";

        // 只获取当前文件夹的文件（不包括子文件夹）
        string[] currentTestFiles = Directory.GetFiles(folderPath, "*.*", SearchOption.TopDirectoryOnly);
        return currentTestFiles;
    }

    [TestMethod]
    [DynamicData(nameof(GetTestFiles), DynamicDataSourceType.Method)]
    public void ValidateImage(string currentTestPage)
    {
        var renderedPage = SkiaSharp.SKBitmap.Decode(currentTestPage);
        var bmp = new SKBitmap(renderedPage.Width, renderedPage.Height);
        var canvas = new SKCanvas(bmp);
        canvas.Clear(SKColors.White);
        canvas.DrawBitmap(renderedPage, 0, 0);
        canvas.Flush();
        canvas.Dispose();

        var engine = new K2ReflowEngine();
        var options = new ReflowOptions
        {
            OutputWidthPx = 500,
            OutputHeightPx = 1600,
            ExplicitScaleFactor = 1.0f,
            MaxColumns = 2,
            EraseVerticalLines = true,
            GenerateMarkedSource = true
        };

        using var result = engine.ReflowPage(bmp, options);
        var outputDir = Path.Combine("gimini_reflow_output", Path.GetFileNameWithoutExtension(currentTestPage));
        Directory.CreateDirectory(outputDir);
        var resultFullPath = Path.Combine(outputDir, "reflowed_page.png");
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(resultFullPath))!);
        for(var i=0; i < result.OutputPages.Count; i++)
        {
            var pagePath = Path.Combine(outputDir, $"reflowed_page_{i + 1}.png");
            using var image = SKImage.FromBitmap(result.OutputPages[i]);
            using var data = image.Encode(SKEncodedImageFormat.Png, 100);
            using var stream = File.Open(pagePath, FileMode.Create, FileAccess.Write);
            data.SaveTo(stream);
        }
        {
            using var image = SKImage.FromBitmap(result.MarkedSourceBitmap);
            using var data = image.Encode(SKEncodedImageFormat.Png, 100);
            using var stream = File.Open(Path.Combine(outputDir, $"detected_lines.png"), FileMode.Create, FileAccess.Write);
            data.SaveTo(stream);
        }
    }

    [TestMethod]
    [DynamicData(nameof(GetTestFiles), DynamicDataSourceType.Method)]
    public void ValidateImage_Tesseract(string currentTestPage)
    {
        var renderedPage = SkiaSharp.SKBitmap.Decode(currentTestPage);
        var bmp = new SKBitmap(renderedPage.Width, renderedPage.Height);
        var canvas = new SKCanvas(bmp);
        canvas.Clear(SKColors.White);
        canvas.DrawBitmap(renderedPage, 0, 0);
        canvas.Flush();
        canvas.Dispose();

        using var detector = new TesseractLayoutDetector("tessdata", "chi_sim+eng");
        var engine = new K2ReflowEngine(detector);
        var options = new ReflowOptions
        {
            OutputWidthPx = 500,
            OutputHeightPx = 1600,
            ExplicitScaleFactor = 1.0f,
            MaxColumns = 2,
            EraseVerticalLines = true,
            GenerateMarkedSource = true
        };

        using var result = engine.ReflowPage(bmp, options);
        var outputDir = Path.Combine("gimini_tess_reflow_output", Path.GetFileNameWithoutExtension(currentTestPage));
        Directory.CreateDirectory(outputDir);
        var resultFullPath = Path.Combine(outputDir, "reflowed_page.png");
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(resultFullPath))!);
        for (var i = 0; i < result.OutputPages.Count; i++)
        {
            var pagePath = Path.Combine(outputDir, $"reflowed_page_{i + 1}.png");
            using var image = SKImage.FromBitmap(result.OutputPages[i]);
            using var data = image.Encode(SKEncodedImageFormat.Png, 100);
            using var stream = File.Open(pagePath, FileMode.Create, FileAccess.Write);
            data.SaveTo(stream);
        }
        {
            using var image = SKImage.FromBitmap(result.MarkedSourceBitmap);
            using var data = image.Encode(SKEncodedImageFormat.Png, 100);
            using var stream = File.Open(Path.Combine(outputDir, $"detected_lines.png"), FileMode.Create, FileAccess.Write);
            data.SaveTo(stream);
        }
    }
}
