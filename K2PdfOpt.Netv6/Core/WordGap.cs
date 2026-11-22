namespace K2PdfOpt.NETv6.Core;

/// <summary>A detected horizontal whitespace gap inside a text row.</summary>
public readonly record struct WordGap(int Width, int CenterX);

/// <summary>Inclusive horizontal span of a candidate word (coordinates local to its parent bitmap).</summary>
public readonly record struct WordSpan(int C1, int C2)
{
    public int Width => C2 - C1 + 1;
}

public sealed record WordGapAnalysis(
    IReadOnlyList<WordGap> Gaps,
    int Threshold,
    IReadOnlyList<WordSpan> Words,
    int XHeight);
