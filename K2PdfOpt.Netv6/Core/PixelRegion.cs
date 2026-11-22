using SkiaSharp;

namespace K2PdfOpt.NETv6.Core;

/// <summary>Inclusive source-image rectangle.</summary>
public readonly record struct PixelRegion(int Left, int Top, int Right, int Bottom)
{
    public int Width => Right - Left + 1;
    public int Height => Bottom - Top + 1;
    public bool IsValid => Width > 0 && Height > 0;
    public SKRectI ToRect() => new(Left, Top, Right + 1, Bottom + 1);
}
