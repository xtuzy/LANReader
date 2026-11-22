namespace K2PdfOpt.Core;

/// <summary>Subset of K2PDFOPT_SETTINGS used by the Python reference pipeline.</summary>
public sealed class K2PdfOptSettings
{
    public double GtrIn { get; set; } = 0.01;
    public double MaxVerticalGapInches { get; set; } = 0.16;
    public double DefectSizePts { get; set; } = 1.0;
    public bool SrcLeftToRight { get; set; } = true;
    public bool SrcTrim { get; set; } = true;
    public bool DetectDoubleRows { get; set; }
    public bool Debug { get; set; } = true;
}

/// <summary>Image-only TEXTROW analogue. Coordinates are inclusive.</summary>
public sealed class TextRow
{
    public int C1 { get; set; }
    public int R1 { get; set; }
    public int C2 { get; set; }
    public int R2 { get; set; }
    public int RowBase { get; set; }
    public int LcHeight { get; set; }
    public int H5050 { get; set; }
    public int CapHeight { get; set; }
    public int Gap { get; set; }
    public int GapBlank { get; set; }
    public double Rat { get; set; }
    public string Type { get; set; } = "undetermined";
    public int RowHeight { get; set; }
    public int BaselineOffset => Math.Clamp(RowBase - R1, 0, Math.Max(0, Height - 1));
    public int Width => C2 - C1 + 1;
    public int Height => R2 - R1 + 1;

    public TextRow() { }
    public TextRow(int c1, int r1, int c2, int r2)
        => (C1, R1, C2, R2) = (c1, r1, c2, r2);
    public TextRow Clone() => (TextRow)MemberwiseClone();
}

public sealed class TextRows
{
    public List<TextRow> TextRow { get; } = [];
    public int N => TextRow.Count;
    public void Clear() => TextRow.Clear();
}

/// <summary>Grayscale page region; pixel values are 0..255, [row,column].</summary>
public sealed class BitmapRegion
{
    public byte[,] Bmp8 { get; set; }
    public int Dpi { get; set; }
    public int BgColor { get; set; }
    public int C1 { get; set; }
    public int R1 { get; set; }
    public int C2 { get; set; }
    public int R2 { get; set; }
    public int[]? RowCount { get; set; }
    public int[]? ColCount { get; set; }
    public TextRow? BBox { get; set; }
    public TextRows TextRows { get; } = new();
    public int Width => Bmp8.GetLength(1);
    public int Height => Bmp8.GetLength(0);

    public BitmapRegion(byte[,] bmp8, int dpi, int bgColor = 250)
    {
        if (dpi <= 0) throw new ArgumentOutOfRangeException(nameof(dpi));
        Bmp8 = bmp8 ?? throw new ArgumentNullException(nameof(bmp8));
        Dpi = dpi;
        BgColor = bgColor;
        C1 = 0; R1 = 0; C2 = Width - 1; R2 = Height - 1;
    }
}
