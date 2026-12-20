namespace Linguamark.Models;

public enum VocabLevel
{
    Beginner = 0,
    Cet4 = 1,
    Cet6 = 2,
    Ielts = 3,
    Gre = 99
}

public enum VocabTier
{
    Core = 0,
    Cet4 = 1,
    Cet6 = 2,
    Ielts = 3,
    Gre = 4,
    Phrase = 5,
    Online = 6
}

public enum GlossDensity
{
    Standard,
    Sparse,
    Off
}

public enum OutputFormat
{
    Text,
    Markdown,
    Html
}

public sealed record WordEntry(
    string Brief,
    string Full,
    VocabTier Level,
    string? Phonetic = null,
    Dictionary<string, string>? PosBriefs = null
);

public sealed record PhraseEntry(
    string Brief,
    string Full
);

public sealed record Token(
    string Surface,
    string Lower,
    string Lemma,
    int StartOffset,
    int EndOffset,
    bool IsContraction
);

public sealed record MatchedWordInfo(
    string Lemma,
    string Surface,
    string BriefMeaning,
    string FullMeaning,
    VocabTier Level,
    string? Phonetic,
    bool IsPhrase,
    bool IsManualLearning = false,
    bool IsOnlineTranslated = false
);

public sealed record WordOccurrence(
    int StartOffset,
    int EndOffset,
    MatchedWordInfo Info,
    string Sentence
);

public sealed class AnalyzerOptions
{
    public VocabLevel Level { get; set; } = VocabLevel.Cet4;
    public GlossDensity Density { get; set; } = GlossDensity.Standard;
    public bool EnablePhraseRecognition { get; set; } = true;
    public bool CheckMidSentenceProperNouns { get; set; } = true;
    public bool DedupePerParagraph { get; set; } = true;
    public OutputFormat Format { get; set; } = OutputFormat.Text;
    public bool IncludePhonetic { get; set; } = false;
    public bool IncludeVocabTable { get; set; } = true;

    // Online fallback translation for words not found in local dictionaries (no AI API required)
    public bool EnableOnlineFallback { get; set; } = true;
    public string TranslateBaseUrl { get; set; } = "https://translate.googleapis.com";
    public bool UseTranslationCache { get; set; } = true;
    public string TargetLang { get; set; } = "zh-CN";
}

public sealed record AnalysisResult(
    string AnnotatedText,
    IReadOnlyList<WordOccurrence> AllOccurrences,
    IReadOnlyList<WordOccurrence> InsertedGlosses,
    int TotalWordCount,
    int OnlineTranslatedCount
);
