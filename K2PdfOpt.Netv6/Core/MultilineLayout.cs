namespace K2PdfOpt.NETv6.Core;

public enum LineJustification
{
    Left,
    Center,
    Right
}

/// <summary>Measured layout properties for one detected source text row.</summary>
public sealed record TextLineLayout(
    int RowIndex,
    LineJustification Justification,
    bool IsIndented,
    bool IsShortLine,
    bool IsParagraphStart,
    bool EndsParagraph,
    double NormalizedWidth,
    double BaselineY);

/// <summary>Aggregate measurements for a group of lines in one text column.</summary>
public sealed record MultilineLayoutAnalysis(
    IReadOnlyList<TextLineLayout> Lines,
    int MedianLineHeight,
    int MedianLineAdvance,
    int MedianXHeight,
    int LeftEdge,
    int RightEdge,
    double MedianLineWidth,
    double MedianCenterX);
