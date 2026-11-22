using SkiaSharp;

namespace K2PdfOpt.NETv6.Core;

/// <summary>
/// A rectangular view over a source bitmap. Bounds use inclusive pixel coordinates,
/// matching the coordinate convention used by k2pdfopt's BMPREGION.
/// </summary>
public sealed class BmpRegion
{
    public SKBitmap Bitmap { get; }
    public int C1 { get; }
    public int R1 { get; }
    public int C2 { get; }
    public int R2 { get; }
    public int Width => C2 - C1 + 1;
    public int Height => R2 - R1 + 1;
    public SKRectI Bounds => new(C1, R1, C2 + 1, R2 + 1);

    public BmpRegion(SKBitmap bitmap, int c1, int r1, int c2, int r2)
    {
        ArgumentNullException.ThrowIfNull(bitmap);
        if (c1 < 0 || r1 < 0 || c2 < c1 || r2 < r1 || c2 >= bitmap.Width || r2 >= bitmap.Height)
            throw new ArgumentOutOfRangeException(nameof(c1), "Region must be a non-empty rectangle inside the bitmap.");
        Bitmap = bitmap;
        C1 = c1; R1 = r1; C2 = c2; R2 = r2;
    }

    public SKBitmap Extract()
    {
        var result = new SKBitmap(Width, Height, Bitmap.ColorType, Bitmap.AlphaType);
        using var canvas = new SKCanvas(result);
        canvas.DrawBitmap(Bitmap, Bounds, new SKRect(0, 0, Width, Height));
        canvas.Flush();
        return result;
    }
}
