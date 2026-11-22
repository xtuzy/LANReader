using K2PdfOpt.Layout;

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
    public void TestMethod1()
    {
        var currentTestFiles = GetTestFiles();

        var renderedPage = SkiaSharp.SKBitmap.Decode(currentTestFiles[0]);

        var width = 1200; var height = 1600; var margin = 64; var xheight = 30; var threshold = 180; var dpi = 200;
        var analyzeRows = false;

        ReflowReport report = ReflowPage.Run(
            renderedPage,
            outputDir: "reflow_output",
            outputWidth: 1200,
            outputHeight: 1600,
            margin: 64,
            targetXHeight: 30,
            threshold: 180,
            dpi: 200);
    }
}
