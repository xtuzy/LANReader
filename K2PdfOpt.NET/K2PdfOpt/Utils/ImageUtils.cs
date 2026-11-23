using SkiaSharp;

namespace K2PdfOpt.Utils;

public static class ImageUtils
{
    public static byte[,] LoadGray(string path)
    {
        using var bitmap = SKBitmap.Decode(path)
            ?? throw new InvalidDataException($"Cannot decode image: {path}");

        return ToGray(bitmap);
    }

    /// <summary>
    /// Converts an image to grayscale after compositing transparency onto white.
    ///
    /// Some scanned-page PNGs are stored as black RGB pixels with the glyph
    /// coverage encoded in the alpha channel (transparent background, partially
    /// transparent antialiased black text). Reading only R/G/B turns such an
    /// image into an all-black page. White compositing recovers the visible page:
    /// gray = (black * alpha) + (white * (1-alpha)).
    /// </summary>
    public static byte[,] ToGray(SKBitmap bitmap)
    {
        ArgumentNullException.ThrowIfNull(bitmap);

        var result = new byte[bitmap.Height, bitmap.Width];

        for (var y = 0; y < bitmap.Height; y++)
        for (var x = 0; x < bitmap.Width; x++)
        {
            var c = bitmap.GetPixel(x, y);
            int a = c.Alpha;

            // Composite each channel against white. This also leaves ordinary
            // opaque RGB/RGBA images unchanged.
            int r = CompositeOnWhite(c.Red, a);
            int g = CompositeOnWhite(c.Green, a);
            int b = CompositeOnWhite(c.Blue, a);

            result[y, x] = (byte)Math.Clamp(
                (int)Math.Round(.299 * r + .587 * g + .114 * b),
                0, 255);
        }

        return result;
    }

    private static int CompositeOnWhite(byte channel, int alpha)
        => (channel * alpha + 255 * (255 - alpha) + 127) / 255;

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

    /// <summary>Expands an inclusive rectangle while keeping it inside the source image.</summary>
    public static (int X1, int Y1, int X2, int Y2) ExpandBox(
        (int X1, int Y1, int X2, int Y2) box, int imageWidth, int imageHeight, int padding)
    {
        return (
            Math.Max(0, box.X1 - padding),
            Math.Max(0, box.Y1 - padding),
            Math.Min(imageWidth - 1, box.X2 + padding),
            Math.Min(imageHeight - 1, box.Y2 + padding));
    }

    // Catmull-Rom cubic interpolation (a = -0.5). Unlike the previous implementation,
    // the cubic flag now actually selects a sharper cubic reconstruction for enlargement.
    private static double CubicWeight(double x)
    {
        x = Math.Abs(x);
        if (x <= 1.0) return 1.5 * x * x * x - 2.5 * x * x + 1.0;
        if (x < 2.0) return -0.5 * x * x * x + 2.5 * x * x - 4.0 * x + 2.0;
        return 0.0;
    }

    public static byte[,] Resize(byte[,] source, int width, int height, bool cubic = true)
    {
        int sourceHeight = source.GetLength(0), sourceWidth = source.GetLength(1);
        if (width <= 0 || height <= 0) throw new ArgumentOutOfRangeException(nameof(width));
        if (sourceWidth == width && sourceHeight == height) return (byte[,])source.Clone();

        var result = new byte[height, width];
        double scaleX = (double)sourceWidth / width;
        double scaleY = (double)sourceHeight / height;
        for (int y = 0; y < height; y++)
        {
            double sy = (y + 0.5) * scaleY - 0.5;
            for (int x = 0; x < width; x++)
            {
                double sx = (x + 0.5) * scaleX - 0.5;
                double value = 0.0, totalWeight = 0.0;
                if (cubic)
                {
                    int ix = (int)Math.Floor(sx), iy = (int)Math.Floor(sy);
                    for (int ky = -1; ky <= 2; ky++)
                    {
                        int py = Math.Clamp(iy + ky, 0, sourceHeight - 1);
                        double wy = CubicWeight(sy - (iy + ky));
                        for (int kx = -1; kx <= 2; kx++)
                        {
                            int px = Math.Clamp(ix + kx, 0, sourceWidth - 1);
                            double weight = wy * CubicWeight(sx - (ix + kx));
                            value += source[py, px] * weight;
                            totalWeight += weight;
                        }
                    }
                }
                else
                {
                    int x0 = Math.Clamp((int)Math.Floor(sx), 0, sourceWidth - 1);
                    int y0 = Math.Clamp((int)Math.Floor(sy), 0, sourceHeight - 1);
                    int x1 = Math.Min(x0 + 1, sourceWidth - 1);
                    int y1 = Math.Min(y0 + 1, sourceHeight - 1);
                    double fx = Math.Clamp(sx - Math.Floor(sx), 0.0, 1.0);
                    double fy = Math.Clamp(sy - Math.Floor(sy), 0.0, 1.0);
                    double a = source[y0, x0] * (1 - fx) + source[y0, x1] * fx;
                    double b = source[y1, x0] * (1 - fx) + source[y1, x1] * fx;
                    value = a * (1 - fy) + b * fy;
                    totalWeight = 1.0;
                }
                if (Math.Abs(totalWeight) > 1e-9) value /= totalWeight;
                result[y, x] = (byte)Math.Clamp((int)Math.Round(value), 0, 255);
            }
        }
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
    public static void SaveSegmentOverlay(byte[,] gray,
        IReadOnlyList<(int X1, int Y1, int X2, int Y2)> boxes, string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        using var bitmap = ToBitmap(gray);
        using var canvas = new SKCanvas(bitmap);
        using var boxPaint = new SKPaint { Color = new SKColor(0, 170, 70), Style = SKPaintStyle.Stroke, StrokeWidth = 1.5f, IsAntialias = true };
        using var labelPaint = new SKPaint { Color = new SKColor(0, 90, 210), TextSize = 12, IsAntialias = true };
        for (int i = 0; i < boxes.Count; i++)
        {
            var b = boxes[i];
            canvas.DrawRect(new SKRect(b.X1, b.Y1, b.X2 + 1, b.Y2 + 1), boxPaint);
            canvas.DrawText(i.ToString(), b.X1, Math.Max(12, b.Y1 - 2), labelPaint);
        }
        canvas.Flush();
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        using var stream = File.Open(path, FileMode.Create, FileAccess.Write);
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
