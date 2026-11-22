using K2PdfOpt.NETv6.Core;

namespace K2PdfOpt.NETv6.Analysis;

public sealed record TextBlock(int FirstRow, int LastRow, int Top, int Bottom, int Left, int Right)
{
    public int Width => Right - Left + 1;
    public int Height => Bottom - Top + 1;
}

/// <summary>
/// Splits a column into text blocks at unusually large vertical gaps. The threshold
/// is expressed as a multiple of the median ordinary line gap, mirroring the intent
/// of k2pdfopt's vertical-break heuristic.
/// </summary>
public sealed class RegionBreakAnalyzer
{
    public IReadOnlyList<TextBlock> Split(TextRows sourceRows, double verticalBreakThreshold = 2.5,
        int minimumRowsPerBlock = 1)
    {
        ArgumentNullException.ThrowIfNull(sourceRows);
        if (verticalBreakThreshold <= 0) throw new ArgumentOutOfRangeException(nameof(verticalBreakThreshold));
        if (sourceRows.Count == 0) return [];

        var rows = sourceRows.WithComputedGaps();
        var ordinaryGaps = rows.Skip(1).Select(x => x.GapBefore).Where(x => x > 0).Order().ToArray();
        var medianGap = ordinaryGaps.Length == 0 ? 0 : ordinaryGaps[ordinaryGaps.Length / 2];
        var medianHeight = Math.Max(1, rows.MedianHeight);
        // If no clear ordinary gap exists, use a fraction of line height as a conservative baseline.
        var baseline = Math.Max(1, medianGap == 0 ? medianHeight * 0.35 : medianGap);
        var splitAt = Math.Max(baseline + 1, (int)Math.Ceiling(baseline * verticalBreakThreshold));

        var result = new List<TextBlock>();
        var first = 0;
        for (var i = 1; i < rows.Count; i++)
        {
            if (rows[i].GapBefore < splitAt) continue;
            AddBlock(first, i - 1);
            first = i;
        }
        AddBlock(first, rows.Count - 1);
        return result;

        void AddBlock(int firstIndex, int lastIndex)
        {
            if (lastIndex - firstIndex + 1 < minimumRowsPerBlock && result.Count > 0)
            {
                var previous = result[^1];
                var current = rows[firstIndex];
                result[^1] = previous with { LastRow = lastIndex, Bottom = rows[lastIndex].R2,
                    Left = Math.Min(previous.Left, rows.Skip(firstIndex).Take(lastIndex-firstIndex+1).Min(x => x.C1)),
                    Right = Math.Max(previous.Right, rows.Skip(firstIndex).Take(lastIndex-firstIndex+1).Max(x => x.C2)) };
                return;
            }
            var slice = rows.Skip(firstIndex).Take(lastIndex - firstIndex + 1).ToArray();
            result.Add(new TextBlock(firstIndex, lastIndex, slice[0].R1, slice[^1].R2,
                slice.Min(x => x.C1), slice.Max(x => x.C2)));
        }
    }
}
