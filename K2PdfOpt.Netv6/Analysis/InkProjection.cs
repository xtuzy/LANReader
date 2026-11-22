using SkiaSharp;

namespace K2PdfOpt.NETv6.Analysis;

/// <summary>Projection helpers used by the bitmap segmentation pipeline.</summary>
internal static class InkProjection
{
    public static (int[] Rows, int[] Columns) Calculate(SKBitmap bitmap, byte threshold)
    {
        var rows = new int[bitmap.Height];
        var columns = new int[bitmap.Width];
        for (var y = 0; y < bitmap.Height; y++)
        for (var x = 0; x < bitmap.Width; x++)
        {
            var c = bitmap.GetPixel(x, y);
            // Composite transparent pixels over white before measuring luminance.
            var a = c.Alpha / 255f;
            var r = c.Red * a + 255f * (1f - a);
            var g = c.Green * a + 255f * (1f - a);
            var b = c.Blue * a + 255f * (1f - a);
            var luma = 0.299f * r + 0.587f * g + 0.114f * b;
            if (luma < threshold)
            {
                rows[y]++;
                columns[x]++;
            }
        }
        return (rows, columns);
    }

    public static List<(int Start, int End)> Runs(int[] projection, int minimumValue)
    {
        var result = new List<(int, int)>();
        var start = -1;
        for (var i = 0; i <= projection.Length; i++)
        {
            var active = i < projection.Length && projection[i] >= minimumValue;
            if (active && start < 0) start = i;
            else if (!active && start >= 0)
            {
                result.Add((start, i - 1));
                start = -1;
            }
        }
        return result;
    }
}
