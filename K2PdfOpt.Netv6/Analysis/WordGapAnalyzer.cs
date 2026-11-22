using K2PdfOpt.NETv6.Core;

namespace K2PdfOpt.NETv6.Analysis;

/// <summary>
/// Ports the gap measurement and adaptive word-gap threshold strategy used by
/// bmpregion_find_gaps / get_word_gap_threshold in k2pdfopt 2.55.
/// Coordinates are relative to the supplied BmpRegion.
/// </summary>
public sealed class WordGapAnalyzer
{
    public WordGapAnalysis Analyze(BmpRegion region, TextRow row, int xHeight, double wordSpacing = -1, byte threshold = 190)
    {
        ArgumentNullException.ThrowIfNull(region);
        ArgumentNullException.ThrowIfNull(row);
        if (row.C1 < 0 || row.R1 < 0 || row.C2 >= region.Width || row.R2 >= region.Height)
            throw new ArgumentOutOfRangeException(nameof(row), "Text row must be inside the supplied region.");
        xHeight = Math.Max(1, xHeight);

        var columnInk = new int[row.Width];
        for (var x = row.C1; x <= row.C2; x++)
        for (var y = row.R1; y <= row.R2; y++)
        {
            var color = region.Bitmap.GetPixel(region.C1 + x, region.R1 + y);
            var a = color.Alpha / 255f;
            var luminance = 0.299f * (color.Red * a + 255f * (1 - a))
                          + 0.587f * (color.Green * a + 255f * (1 - a))
                          + 0.114f * (color.Blue * a + 255f * (1 - a));
            if (luminance < threshold) columnInk[x - row.C1]++;
        }

        var gaps = FindGaps(columnInk, row.C1, xHeight);
        var wordGapThreshold = GetWordGapThreshold(gaps, row.Width, xHeight, wordSpacing);
        var words = SplitWords(row.C1, row.C2, gaps, wordGapThreshold);
        return new WordGapAnalysis(gaps, wordGapThreshold, words, xHeight);
    }

    /// <summary>
    /// C-port equivalent of bmpregion_find_gaps: find a low-ink valley between
    /// adjacent glyph runs and retain the valley's minimum-ink column as its center.
    /// </summary>
    private static List<WordGap> FindGaps(int[] projection, int xOffset, int xHeight)
    {
        const int thresholdLow = 10;
        const int thresholdHigh = 20;
        var result = new List<WordGap>();
        var x = 0;
        while (x < projection.Length)
        {
            while (x < projection.Length && projection[x] < thresholdHigh) x++;
            if (x >= projection.Length) break;
            while (x < projection.Length && projection[x] >= thresholdLow) x++;
            if (x >= projection.Length - 1) break;

            var gapStart = x;
            var minColumn = x;
            var maxScan = 2 * xHeight;
            while (x < projection.Length && x - gapStart <= maxScan)
            {
                if (projection[x] < projection[minColumn]) minColumn = x;
                if (projection[x] > thresholdHigh) break;
                x++;
            }
            if (x >= projection.Length) break;
            result.Add(new WordGap(x - gapStart, xOffset + minColumn));
            x = minColumn + 1;
        }
        return result;
    }

    /// <summary>
    /// C# translation of the v2.55 adaptive threshold selection. Large gaps are
    /// sorted first; the strongest natural break near the expected word count wins.
    /// </summary>
    private static int GetWordGapThreshold(IReadOnlyList<WordGap> gaps, int rowWidth,
        int xHeight, double wordSpacing)
    {
        var minimum = (int)Math.Round(Math.Abs(wordSpacing) * xHeight);
        if (gaps.Count == 0) return minimum;

        var descending = gaps.OrderByDescending(g => g.Width).ToArray();
        var expected = (double)rowWidth / (6 * xHeight) - 1.0;
        if (expected <= 0 || (expected < 1.5 && (double)descending[0].Width / xHeight < 0.2))
        {
            var noBreak = (int)(descending[^1].Width + 0.1);
            return wordSpacing < 0 ? Math.Max(noBreak, minimum) : noBreak;
        }
        if (wordSpacing >= 0 || gaps.Count < 2) return minimum;
        if (expected < 0.1) expected = 0.1;

        var changes = new List<(int Change, int Count)>();
        for (var i = 0; i < descending.Length - 1; i++)
            changes.Add((descending[i].Width - descending[i + 1].Width, i + 1));
        changes = changes.OrderByDescending(x => x.Change).ToList();

        var bestIndex = -1;
        var bestPosition = -1.0;
        for (var i = 0; i < changes.Count; i++)
        {
            var change = changes[i].Change;
            if ((double)change / xHeight < 0.1) break;
            if (i > 0 && (double)(changes[i - 1].Change - change) / xHeight > 0.35) break;
            if (i > 0 && (double)descending[changes[i].Count].Width /
                         Math.Max(1, descending[changes[i - 1].Count].Width) > 0.6) continue;
            var position = changes[i].Count / expected;
            if (bestPosition < 0 || Math.Abs(position - 1.0) < Math.Abs(bestPosition - 1.0))
            {
                bestPosition = position;
                bestIndex = i;
            }
        }

        var threshold = -1;
        if (bestIndex >= 0)
        {
            var count = changes[bestIndex].Count;
            threshold = (descending[count].Width + descending[count - 1].Width) / 2;
        }
        else
        {
            for (var i = 0; i < changes.Count; i++)
            {
                var change = changes[i].Change;
                if ((double)change / xHeight < 0.07) break;
                if (i == 0 && gaps.Count <= 2)
                {
                    threshold = (descending[0].Width + descending[1].Width) / 2;
                    break;
                }
                var count = changes[i].Count;
                var relativeCount = count / expected;
                var dominant = i == 0 && i + 1 < changes.Count &&
                               (double)changes[i + 1].Change / Math.Max(1, change) < 0.6;
                if (dominant || (relativeCount > 0.3 && relativeCount < 3.5))
                {
                    threshold = (descending[count].Width + descending[count - 1].Width) / 2;
                    break;
                }
            }
        }

        if (threshold < 0)
        {
            if (expected < 3.5)
            {
                if ((double)descending[0].Width / xHeight < 0.15)
                    threshold = (int)(descending[0].Width + 0.1);
                else
                {
                    var index = Math.Min(descending.Length - 1, (int)(2.0 * expected + 0.5));
                    threshold = (int)(descending[index].Width + 0.1 * xHeight);
                }
            }
            else
            {
                var index = Math.Min(descending.Length - 1, (int)(0.35 * expected + 0.5));
                threshold = descending[index].Width;
                threshold = threshold > 0.4 * xHeight ? threshold / 2 : threshold - (int)(0.1 * xHeight);
                threshold = Math.Max(0, threshold);
            }
        }
        return Math.Max(threshold, minimum);
    }

    private static IReadOnlyList<WordSpan> SplitWords(int left, int right,
        IReadOnlyList<WordGap> gaps, int threshold)
    {
        var splitPositions = gaps.Where(g => g.Width >= threshold)
            .Select(g => g.CenterX).Order().ToArray();
        var words = new List<WordSpan>();
        var start = left;
        foreach (var split in splitPositions)
        {
            var end = Math.Min(right, split);
            if (end - start + 1 >= 3) words.Add(new WordSpan(start, end));
            start = Math.Max(start, split + 1);
        }
        if (right - start + 1 >= 3) words.Add(new WordSpan(start, right));
        if (words.Count == 0 && right >= left) words.Add(new WordSpan(left, right));
        return words;
    }
}
