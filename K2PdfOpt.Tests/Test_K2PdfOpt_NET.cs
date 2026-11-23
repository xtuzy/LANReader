using K2PdfOpt.Layout;
using SkiaSharp;
using System.Reflection;

namespace K2PdfOpt.Tests;

[TestClass]
public class Test_K2PdfOpt_NET
{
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
        var c = new SKBitmap(renderedPage.Width, renderedPage.Height);
        var canvas = new SKCanvas(c);
        canvas.Clear(SKColors.White);
        canvas.DrawBitmap(renderedPage,0,0);
        canvas.Flush();
        canvas.Dispose();

        ReflowReport report = ReflowPage.Run(
            c,
            outputDir: Path.Combine("reflow_output", Path.GetFileNameWithoutExtension(currentTestPage)),
            outputWidth: 1200,
            outputHeight: 1600,
            margin: 64,
            targetXHeight: 30,
            threshold: 180,
            dpi: 200);
    }
}
