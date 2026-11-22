using System.Text.Json;
using K2PdfOpt.Core;
using K2PdfOpt.Utils;
using SkiaSharp;

namespace K2PdfOpt.Analysis;

/// <summary>Equivalent of the Python run_analysis.py diagnostic entry point.</summary>
public static class RowAnalysisRunner
{
    public static object Run(string inputPath, string outputDir, int dpi = 150)
        => RunCore(ImageUtils.LoadGray(inputPath), inputPath, outputDir, dpi);

    public static object Run(SKBitmap source, string outputDir, int dpi = 150)
        => RunCore(ImageUtils.ToGray(source), "<SKBitmap>", outputDir, dpi);

    public static object Run(byte[,] gray, string outputDir, int dpi = 150)
        => RunCore(gray, "<gray-buffer>", outputDir, dpi);

    private static object RunCore(byte[,] gray, string inputPath, string outputDir, int dpi)
    {
        Directory.CreateDirectory(outputDir);
        var region = bmpregion.bmpregion_init(gray, dpi, 250);
        var settings = new K2PdfOptSettings();
        var result = bmpregion.bmpregion_find_textrows(region, settings);
        ImageUtils.SaveGray(gray, Path.Combine(outputDir, "01_input_gray.png"));

        using (var writer = new StreamWriter(Path.Combine(outputDir, "02_rowcount.csv")))
        {
            writer.WriteLine("y,black_pixel_count");
            if (region.RowCount is not null)
                for (int y = 0; y < region.RowCount.Length; y++) writer.WriteLine($"{y},{region.RowCount[y]}");
        }
        using (var writer = new StreamWriter(Path.Combine(outputDir, "03_row_threshold.csv")))
        {
            writer.WriteLine("y,rowthresh");
            for (int i = 0; i < result.RowThreshold.Length; i++) writer.WriteLine($"{region.R1 + i},{result.RowThreshold[i]}");
        }
        SaveThresholdPlot(result.RowThreshold, region.R1, Path.Combine(outputDir, "04_row_threshold_plot.png"));
        ImageUtils.SaveOverlay(gray, result.Rows.Select(r => (r.C1, r.R1, r.C2, r.R2)).ToList(), Path.Combine(outputDir, "05_detected_rows.png"));
        var report = new
        {
            input = inputPath, size = new[] { gray.GetLength(1), gray.GetLength(0) }, dpi,
            region = new { c1 = region.C1, r1 = region.R1, c2 = region.C2, r2 = region.R2 },
            bgcolor = region.BgColor, rhmean_pixels = result.RhMeanPixels, rhmin_pix = result.RhMinPix,
            brcmin = result.BrcMin, row_count = result.Rows.Count,
            rows = result.Rows.Select(r => new { c1 = r.C1, r1 = r.R1, c2 = r.C2, r2 = r.R2,
                rowbase = r.RowBase, lcheight = r.LcHeight, h5050 = r.H5050, capheight = r.CapHeight,
                gap = r.Gap, gapblank = r.GapBlank, rat = r.Rat, type = r.Type, rowheight = r.RowHeight }),
            note = "Converted from the Python first-pass row analysis implementation; not all upstream k2pdfopt TEXTROW processing is implemented."
        };
        File.WriteAllText(Path.Combine(outputDir, "06_report.json"), JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
        return report;
    }

    private static void SaveThresholdPlot(int[] values, int yOffset, string path)
    {
        int width = 1400, height = 420, left = 60, right = 20, top = 20, bottom = 48;
        using var bitmap = new SKBitmap(width, height);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.White);
        using var axis = new SKPaint { Color = SKColors.Gray, StrokeWidth = 1, IsAntialias = true };
        using var curve = new SKPaint { Color = new SKColor(35, 105, 190), StrokeWidth = 1.5f, IsAntialias = true, Style = SKPaintStyle.Stroke };
        using var split = new SKPaint { Color = new SKColor(220, 70, 70), StrokeWidth = 1, PathEffect = SKPathEffect.CreateDash([6, 4], 0) };
        using var blank = new SKPaint { Color = new SKColor(40, 150, 90), StrokeWidth = 1, PathEffect = SKPathEffect.CreateDash([2, 4], 0) };
        using var text = new SKPaint { Color = SKColors.Black, TextSize = 13, IsAntialias = true };
        float plotW = width - left - right, plotH = height - top - bottom;
        int max = Math.Max(50, values.Length == 0 ? 50 : values.Max());
        canvas.DrawLine(left, top, left, top + plotH, axis);
        canvas.DrawLine(left, top + plotH, width - right, top + plotH, axis);
        float y10 = top + plotH - 10f / max * plotH, y40 = top + plotH - 40f / max * plotH;
        canvas.DrawLine(left, y10, width - right, y10, split);
        canvas.DrawLine(left, y40, width - right, y40, blank);
        canvas.DrawText("10: row split threshold", left + 8, y10 - 4, text);
        canvas.DrawText("40: blank cutoff", left + 8, y40 - 4, text);
        if (values.Length > 0)
        {
            using var p = new SKPath();
            for (int i = 0; i < values.Length; i++)
            {
                float x = left + (values.Length == 1 ? 0 : i * plotW / (values.Length - 1));
                float y = top + plotH - Math.Clamp(values[i], 0, max) * plotH / max;
                if (i == 0) p.MoveTo(x, y); else p.LineTo(x, y);
            }
            canvas.DrawPath(p, curve);
        }
        canvas.DrawText($"Image row y (start {yOffset})", width / 2f - 60, height - 12, text);
        canvas.DrawText("rowthresh", 5, 18, text);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        using var stream = File.Open(path, FileMode.Create, FileAccess.Write);
        data.SaveTo(stream);
    }
}
