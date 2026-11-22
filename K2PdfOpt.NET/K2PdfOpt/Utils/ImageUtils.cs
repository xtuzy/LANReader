using SkiaSharp;

namespace K2PdfOpt.Utils;

public static class ImageUtils
{
    public static byte[,] LoadGray(string path)
    {
        using var bitmap = SKBitmap.Decode(path) ?? throw new InvalidDataException($"Cannot decode image: {path}");
        var result = new byte[bitmap.Height, bitmap.Width];
        for (var y = 0; y < bitmap.Height; y++)
        for (var x = 0; x < bitmap.Width; x++)
        {
            var c = bitmap.GetPixel(x, y);
            result[y, x] = (byte)Math.Clamp((int)Math.Round(.299 * c.Red + .587 * c.Green + .114 * c.Blue), 0, 255);
        }
        return result;
    }

    public static byte[,] ToGray(SKBitmap bitmap)
    {
        var result = new byte[bitmap.Height, bitmap.Width];
        for (var y = 0; y < bitmap.Height; y++)
        for (var x = 0; x < bitmap.Width; x++)
        {
            var c = bitmap.GetPixel(x, y);
            result[y, x] = (byte)Math.Clamp((int)Math.Round(.299 * c.Red + .587 * c.Green + .114 * c.Blue), 0, 255);
        }
        return result;
    }

    public static SKBitmap ToBitmap(byte[,] gray)
    {
        int h = gray.GetLength(0), w = gray.GetLength(1);
        var bitmap = new SKBitmap(new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Opaque));
        for (var y = 0; y < h; y++)
        for (var x = 0; x < w; x++)
        {
            var v = gray[y, x];
            bitmap.SetPixel(x, y, new SKColor(v, v, v, 255));
        }
        return bitmap;
    }

    public static void SaveGray(byte[,] gray, string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        using var bitmap = ToBitmap(gray);
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        using var stream = File.Open(path, FileMode.Create, FileAccess.Write);
        data.SaveTo(stream);
    }

    public static void SaveMask(byte[,] mask, string path)
    {
        var gray = new byte[mask.GetLength(0), mask.GetLength(1)];
        for (var y = 0; y < gray.GetLength(0); y++)
        for (var x = 0; x < gray.GetLength(1); x++) gray[y, x] = mask[y, x] == 0 ? (byte)0 : (byte)255;
        SaveGray(gray, path);
    }

    public static byte[,] Crop(byte[,] source, int x1, int y1, int x2, int y2)
    {
        x1 = Math.Clamp(x1, 0, source.GetLength(1) - 1);
        x2 = Math.Clamp(x2, 0, source.GetLength(1) - 1);
        y1 = Math.Clamp(y1, 0, source.GetLength(0) - 1);
        y2 = Math.Clamp(y2, 0, source.GetLength(0) - 1);
        if (x2 < x1 || y2 < y1) throw new ArgumentException("Invalid crop rectangle.");
        var result = new byte[y2 - y1 + 1, x2 - x1 + 1];
        for (var y = y1; y <= y2; y++)
        for (var x = x1; x <= x2; x++) result[y - y1, x - x1] = source[y, x];
        return result;
    }

    public static byte[,] Resize(byte[,] source, int width, int height, bool cubic = true)
    {
        using var src = ToBitmap(source);
        using var dst = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Opaque));
        using (var canvas = new SKCanvas(dst))
        {
            canvas.Clear(SKColors.White);
            // Skia linear sampling is used for both paths; downscaling remains antialiased by the raster backend.
            var sampling = new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.None);
            canvas.DrawImage(SKImage.FromBitmap(src), new SKRect(0, 0, width, height), sampling);
            canvas.Flush();
        }
        var result = new byte[height, width];
        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++) result[y, x] = dst.GetPixel(x, y).Red;
        return result;
    }

    public static byte[,] ResizeCrop(byte[,] gray, (int X1, int Y1, int X2, int Y2) box, double scale)
    {
        var crop = Crop(gray, box.X1, box.Y1, box.X2, box.Y2);
        var nw = Math.Max(1, (int)Math.Round(crop.GetLength(1) * scale));
        var nh = Math.Max(1, (int)Math.Round(crop.GetLength(0) * scale));
        return Resize(crop, nw, nh, cubic: scale >= 1);
    }

    public static void SaveOverlay(byte[,] gray, IReadOnlyList<(int X1, int Y1, int X2, int Y2)> boxes,
        string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        using var bitmap = ToBitmap(gray);
        using var canvas = new SKCanvas(bitmap);
        using var paint = new SKPaint { Color = new SKColor(230, 30, 30), Style = SKPaintStyle.Stroke, StrokeWidth = 2, IsAntialias = true };
        using var textPaint = new SKPaint { Color = new SKColor(20, 70, 220), TextSize = 14, IsAntialias = true };
        for (var i = 0; i < boxes.Count; i++)
        {
            var b = boxes[i];
            canvas.DrawRect(new SKRect(b.X1, b.Y1, b.X2 + 1, b.Y2 + 1), paint);
            canvas.DrawText(i.ToString(), b.X1, Math.Max(12, b.Y1 - 3), textPaint);
        }
        canvas.Flush();
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        using var stream = File.Open(path, FileMode.Create, FileAccess.Write);
        data.SaveTo(stream);
    }

    /// <summary>Draws the exact source rectangles used as glyph/character image units.</summary>
    public static void SaveSegmentOverlay(
    byte[,] gray,
    IReadOnlyList<(int X1, int Y1, int X2, int Y2)> boxes,
    string path)
    {
        Directory.CreateDirectory(
            Path.GetDirectoryName(Path.GetFullPath(path))!);

        using var bitmap = ToBitmap(gray);
        using var canvas = new SKCanvas(bitmap);

        using var boxPaint = new SKPaint
        {
            Color = new SKColor(0, 180, 70),
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 1.5f,
            IsAntialias = true
        };

        using var textPaint = new SKPaint
        {
            Color = new SKColor(0, 100, 220),
            TextSize = 11,
            IsAntialias = true
        };

        for (int i = 0; i < boxes.Count; i++)
        {
            var b = boxes[i];

            var rect = new SKRect(
                b.X1,
                b.Y1,
                b.X2 + 1,
                b.Y2 + 1);

            canvas.DrawRect(rect, boxPaint);

            canvas.DrawText(
                i.ToString(),
                b.X1,
                Math.Max(11, b.Y1 - 2),
                textPaint);
        }

        canvas.Flush();

        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(
            SKEncodedImageFormat.Png,
            100);

        using var stream = File.Open(
            path,
            FileMode.Create,
            FileAccess.Write);

        data.SaveTo(stream);
    }

    public static byte[,] Paste(byte[,] destination, byte[,] source, int x, int y)
    {
        for (var sy = 0; sy < source.GetLength(0); sy++)
        for (var sx = 0; sx < source.GetLength(1); sx++)
        {
            int dx = x + sx, dy = y + sy;
            if ((uint)dx < (uint)destination.GetLength(1) && (uint)dy < (uint)destination.GetLength(0))
                destination[dy, dx] = source[sy, sx];
        }
        return destination;
    }
}
