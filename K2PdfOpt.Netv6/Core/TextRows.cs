namespace K2PdfOpt.NETv6.Core;

/// <summary>Ordered text-row collection with row-height and inter-row statistics.</summary>
public sealed class TextRows : IReadOnlyList<TextRow>
{
    private readonly List<TextRow> _items = [];
    public int Count => _items.Count;
    public TextRow this[int index] => _items[index];
    public IEnumerator<TextRow> GetEnumerator() => _items.GetEnumerator();
    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();

    public void Add(TextRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (_items.Count > 0 && row.R1 < _items[^1].R1)
            throw new ArgumentException("Text rows must be added in top-to-bottom order.", nameof(row));
        _items.Add(row);
    }

    public int MedianHeight => Median(_items.Select(x => x.Height));
    public int MedianGap => Median(_items.Skip(1).Select((x, i) => Math.Max(0, x.R1 - _items[i].R2 - 1)));

    /// <summary>
    /// Rebuilds GapBefore values. The first row has a zero preceding gap.
    /// </summary>
    public TextRows WithComputedGaps()
    {
        var result = new TextRows();
        for (var i = 0; i < _items.Count; i++)
        {
            var row = _items[i];
            var gap = i == 0 ? 0 : Math.Max(0, row.R1 - _items[i - 1].R2 - 1);
            result.Add(row with { GapBefore = gap });
        }
        return result;
    }

    /// <summary>Removes isolated tiny specks relative to the median text-row height.</summary>
    public TextRows RemoveSmallDefects(double minimumHeightFraction = 0.28)
    {
        if (_items.Count < 3) return this;
        var median = Math.Max(1, MedianHeight);
        var minHeight = Math.Max(1, (int)Math.Floor(median * minimumHeightFraction));
        var result = new TextRows();
        foreach (var row in _items)
        {
            if (row.Height >= minHeight || row.BlackPixelCount >= median * median * 0.12)
                result.Add(row);
        }
        return result.WithComputedGaps();
    }

    private static int Median(IEnumerable<int> values)
    {
        var a = values.Order().ToArray();
        if (a.Length == 0) return 0;
        var m = a.Length / 2;
        return a.Length % 2 == 0 ? (a[m - 1] + a[m]) / 2 : a[m];
    }
}
