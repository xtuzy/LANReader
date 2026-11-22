using K2PdfOpt.NETv6;
using K2PdfOpt.NETv6.Core;
using SkiaSharp;

namespace K2PdfOpt.Tests
{
    [TestClass]
    public sealed class Test_K2PdfOpt_NETv6
    {
        
        [TestMethod]
        public void TestMethod1()
        {
            var folderPath = "Resources";

            // 只获取当前文件夹的文件（不包括子文件夹）
            string[] currentTestFiles = Directory.GetFiles(folderPath, "*.*", SearchOption.TopDirectoryOnly);

            var source = SkiaSharp.SKBitmap.Decode(currentTestFiles[0]);

            var converter = new K2PdfOptConverter();
            var rows = converter.AnalyzeTextRows(source);
            var blocks = converter.AnalyzeTextBlocks(rows);
            var layout = converter.AnalyzeMultilineLayout(rows);

            var options = new K2PdfOptOptions
            {
                OutputWidth = 500,
                OutputHeight = 1600,
                TargetXHeight = 28,
                MarginLeft = 48,
                MarginRight = 48
            };

            var targetFolder = Directory.CreateDirectory("Output");
            // Caller owns and must dispose every returned SKBitmap.
            var pages = converter.ConvertPages(source, options);
            foreach (var page in pages)
            {
                // 保存为 PNG 文件
                using (var image = SKImage.FromBitmap(page))
                using (var data = image.Encode(SKEncodedImageFormat.Png, 100))
                using (var stream = File.OpenWrite(Path.Combine(targetFolder.FullName, Path.GetFileName(currentTestFiles[0]))))
                {
                    data.SaveTo(stream);
                }

                page.Dispose();
            }
        }
    }
}
