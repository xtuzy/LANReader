namespace K2PdfOpt.NETv6.Core;

/// <summary>
/// A detected horizontal ink band. Coordinates are inclusive and relative to
/// the bitmap represented by the containing BmpRegion.
/// </summary>
public sealed record TextRow(
    int C1,
    int R1,
    int C2,
    int R2,
    int BlackPixelCount,
    int GapBefore = 0)
{
    public int Width => C2 - C1 + 1;
    public int Height => R2 - R1 + 1;
    public double CenterX => (C1 + C2) * 0.5;
    public double CenterY => (R1 + R2) * 0.5;
}
