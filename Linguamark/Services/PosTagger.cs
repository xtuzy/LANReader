using System.Text.RegularExpressions;
using Linguamark.Models;

namespace Linguamark.Services;

/// <summary>
/// Lightweight rule-based English POS tagger and POS-aware gloss selector,
/// ported from LinguaMark's src/shared/pos.ts (no AI required).
/// </summary>
public static partial class PosTagger
{
    private static readonly HashSet<string> Determiners = new(StringComparer.OrdinalIgnoreCase)
    {
        "a", "an", "the", "this", "that", "these", "those", "my", "your",
        "his", "her", "its", "our", "their", "no", "any", "some", "every",
        "each", "another", "such"
    };

    private static readonly HashSet<string> SingularDeterminers = new(StringComparer.OrdinalIgnoreCase)
    {
        "a", "an", "this", "that", "every", "each", "another"
    };

    private static readonly HashSet<string> DegreeAdverbs = new(StringComparer.OrdinalIgnoreCase)
    {
        "very", "quite", "rather", "too", "so", "more", "most", "less", "least",
        "extremely", "highly", "deeply", "truly", "fairly", "pretty", "really",
        "remarkably", "increasingly", "particularly", "especially"
    };

    private static readonly HashSet<string> ModalsAndDoAux = new(StringComparer.OrdinalIgnoreCase)
    {
        "will", "would", "can", "could", "shall", "should", "may", "might", "must",
        "do", "does", "did", "don't", "doesn't", "didn't", "won't", "wouldn't",
        "can't", "couldn't", "shouldn't", "mustn't"
    };

    private static readonly HashSet<string> InterveningVerbAdverbs = new(StringComparer.OrdinalIgnoreCase)
    {
        "not", "never", "also", "still", "always", "often", "just", "even",
        "only", "soon", "readily", "easily", "quickly"
    };

    private static readonly HashSet<string> BeForms = new(StringComparer.OrdinalIgnoreCase)
    {
        "am", "is", "are", "was", "were", "be", "been", "being"
    };

    private static readonly HashSet<string> HaveForms = new(StringComparer.OrdinalIgnoreCase)
    {
        "have", "has", "had", "having"
    };

    private static readonly HashSet<string> LinkingVerbs = new(StringComparer.OrdinalIgnoreCase)
    {
        "is", "are", "was", "were", "be", "been", "seem", "seems", "seemed",
        "appear", "appears", "appeared", "become", "becomes", "became",
        "remain", "remains", "remained", "prove", "proves", "proved",
        "feel", "feels", "felt", "sound", "sounds", "sounded",
        "look", "looks", "looked"
    };

    private static readonly HashSet<string> Prepositions = new(StringComparer.OrdinalIgnoreCase)
    {
        "of", "in", "on", "at", "for", "with", "from", "by", "into", "onto",
        "upon", "about", "under", "over", "through", "between", "among", "amid",
        "within", "without", "despite", "during", "before", "after", "beside",
        "behind", "beyond", "toward", "towards", "against", "across", "along",
        "around", "via", "per"
    };

    private static readonly HashSet<string> PrepBeforeTo = new(StringComparer.OrdinalIgnoreCase)
    {
        "compared", "due", "according", "prior", "close", "next", "related",
        "similar", "subject", "opposed", "dedicated", "devoted", "committed",
        "accustomed", "used", "key", "approach", "answer", "solution",
        "response", "reaction", "threat", "barrier", "obstacle", "access",
        "attention", "refer", "refers", "referred", "lead", "leads", "led",
        "contribute", "contributes", "contributed", "listen", "belong", "object",
        "react", "respond", "stick", "subscribe", "turn", "return", "go", "went",
        "come", "came", "move", "moved", "travel", "traveled", "head", "headed"
    };

    private static readonly HashSet<string> InfinitiveTriggersBeforeTo = new(StringComparer.OrdinalIgnoreCase)
    {
        "want", "wants", "wanted", "need", "needs", "needed", "try", "tries", "tried",
        "attempt", "attempts", "attempted", "seek", "seeks", "sought",
        "aim", "aims", "aimed", "fail", "fails", "failed", "manage", "manages", "managed",
        "tend", "tends", "tended", "seem", "seems", "seemed", "appear", "appears", "appeared",
        "hope", "hopes", "hoped", "plan", "plans", "planned", "decide", "decides", "decided",
        "choose", "chooses", "chose", "expect", "expects", "expected",
        "learn", "learns", "learned", "begin", "begins", "began", "start", "starts", "started",
        "continue", "continues", "continued", "help", "helps", "helped",
        "allow", "allows", "allowed", "enable", "enables", "enabled",
        "force", "forces", "forced", "encourage", "encourages", "encouraged",
        "require", "requires", "required", "likely", "unlikely", "able", "unable",
        "ready", "willing", "eager", "hard", "easy", "difficult", "impossible",
        "possible", "necessary", "important", "how", "what", "where", "when", "whether",
        "order", "so", "in"
    };

    private static readonly HashSet<string> ObjectStarters = new(StringComparer.OrdinalIgnoreCase)
    {
        "a", "an", "the", "this", "that", "these", "those", "my", "your", "his",
        "her", "its", "our", "their", "it", "them", "him", "me", "us", "you",
        "something", "anything", "everything", "nothing", "someone", "anyone"
    };

    private static readonly HashSet<string> NonAdverbLyWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "early", "daily", "weekly", "monthly", "yearly", "hourly", "nightly",
        "friendly", "lovely", "lonely", "likely", "unlikely", "lively",
        "deadly", "costly", "timely", "orderly", "elderly", "silly", "ugly",
        "holy", "only", "rely", "reply", "supply", "apply", "imply", "comply",
        "multiply", "ally", "rally", "bully", "belly", "jelly", "folly", "jolly",
        "italy", "family", "assembly", "anomaly", "monopoly"
    };

    private static readonly HashSet<string> NonHeadNounWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "and", "or", "but", "yet", "so", "for", "nor", "of", "in", "on", "at",
        "to", "with", "from", "by", "as", "than", "that", "which", "who",
        "whom", "whose", "where", "when", "while", "if", "because", "although",
        "though", "is", "are", "was", "were", "be", "been", "has", "have", "had",
        "will", "would", "can", "could", "may", "might", "must", "should"
    };

    private static readonly HashSet<string> SingularSWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "class", "glass", "grass", "pass", "mass", "loss", "boss", "cross",
        "process", "progress", "success", "access", "address", "express",
        "stress", "press", "guess", "mess", "less", "plus", "thus", "bus",
        "gas", "yes", "this", "his", "its", "lens", "basis", "crisis",
        "analysis", "thesis", "focus", "status", "bonus", "virus", "campus",
        "genus", "chaos", "ethos", "bias"
    };

    private static bool HasBoundaryPunct(string rawText, int fromOffset, int toOffset)
    {
        if (fromOffset < 0 || toOffset > rawText.Length || toOffset <= fromOffset)
            return false;
        for (int i = fromOffset; i < toOffset; i++)
        {
            char c = rawText[i];
            if (!char.IsWhiteSpace(c))
                return true;
        }
        return false;
    }

    public static string? InferTokenPos(IReadOnlyList<Token> tokens, int index, string rawText)
    {
        if (index < 0 || index >= tokens.Count)
            return null;

        var curr = tokens[index];
        var rawPrev = index > 0 ? tokens[index - 1] : null;
        bool leftPunct = rawPrev == null || HasBoundaryPunct(rawText, rawPrev.EndOffset, curr.StartOffset);
        var prev = leftPunct ? null : rawPrev;

        var rawPrev2 = index > 1 ? tokens[index - 2] : null;
        var prev2 = (prev != null && rawPrev2 != null && !HasBoundaryPunct(rawText, rawPrev2.EndOffset, prev.StartOffset))
            ? rawPrev2
            : null;

        var rawNext = index + 1 < tokens.Count ? tokens[index + 1] : null;
        bool rightPunct = rawNext != null
            ? HasBoundaryPunct(rawText, curr.EndOffset, rawNext.StartOffset)
            : (curr.EndOffset < rawText.Length &&
               Regex.IsMatch(rawText.Substring(curr.EndOffset, Math.Min(4, rawText.Length - curr.EndOffset)), @"[.,;:!?)]"));
        var next = rightPunct ? null : rawNext;

        string low = curr.Lower;

        // 1. Morphological -ly adverbs
        if (low.EndsWith("ly", StringComparison.Ordinal) && low.Length >= 5 && !NonAdverbLyWords.Contains(low))
            return "adv";

        // 2. Inflected -ed / -ing verb forms
        bool isEdInflection = (low.EndsWith("ed", StringComparison.Ordinal) || low.EndsWith("ied", StringComparison.Ordinal))
                              && low.Length >= 4 && low != curr.Lemma;
        if (isEdInflection)
        {
            if (prev != null && HaveForms.Contains(prev.Lower))
                return "v";
            if (prev != null && (Determiners.Contains(prev.Lower) || Prepositions.Contains(prev.Lower))
                && next != null && !NonHeadNounWords.Contains(next.Lower))
                return "adj";
            return "v";
        }

        bool isIngInflection = low.EndsWith("ing", StringComparison.Ordinal) && low.Length >= 5 && low != curr.Lemma;
        if (isIngInflection)
        {
            if (prev != null && BeForms.Contains(prev.Lower))
                return "v";
            if (next != null && ObjectStarters.Contains(next.Lower))
                return "v";
            if (prev != null && Determiners.Contains(prev.Lower) && next != null && !NonHeadNounWords.Contains(next.Lower))
                return "adj";
        }

        // 3. Modal / auxiliary / infinitive verb slots
        if (prev != null && ModalsAndDoAux.Contains(prev.Lower))
            return "v";

        if (prev != null && prev2 != null &&
            (InterveningVerbAdverbs.Contains(prev.Lower) ||
             (prev.Lower.EndsWith("ly", StringComparison.Ordinal) && !NonAdverbLyWords.Contains(prev.Lower))) &&
            ModalsAndDoAux.Contains(prev2.Lower))
            return "v";

        if (prev != null && prev.Lower == "to" &&
            (prev2 == null || !PrepBeforeTo.Contains(prev2.Lower)) &&
            (!low.EndsWith('s') || SingularSWords.Contains(low)) &&
            ((prev2 != null && InfinitiveTriggersBeforeTo.Contains(prev2.Lower)) ||
             rightPunct || next == null ||
             ObjectStarters.Contains(next.Lower) ||
             Prepositions.Contains(next.Lower) ||
             InterveningVerbAdverbs.Contains(next.Lower) ||
             next.Lower.EndsWith("ly", StringComparison.Ordinal)))
        {
            return "v";
        }

        // 4. Degree adverb + adj/adv
        if (prev != null && DegreeAdverbs.Contains(prev.Lower))
            return "adj";

        // 5. Linking verb + adj (when followed by punct or end of clause)
        if (prev != null && LinkingVerbs.Contains(prev.Lower) && (rightPunct || next == null))
            return "adj";

        // 6. Determiner + noun (or adj before noun)
        if (prev != null && Determiners.Contains(prev.Lower))
        {
            if (rightPunct || next == null || NonHeadNounWords.Contains(next.Lower))
                return "n";
            if (SingularDeterminers.Contains(prev.Lower) && next.Lower.EndsWith('s') && !SingularSWords.Contains(next.Lower))
                return "adj";
            return null;
        }

        return null;
    }

    [GeneratedRegex(@"(?:^|[；;]\s*)(n|v|vt|vi|a|adj|ad|adv)\.", RegexOptions.IgnoreCase)]
    private static partial Regex PosTagRegex();

    public static bool CanTakeInflectionS(string fullMeaning)
    {
        var matches = PosTagRegex().Matches(fullMeaning);
        if (matches.Count == 0)
            return true;
        foreach (Match m in matches)
        {
            string t = m.Groups[1].Value.ToLowerInvariant();
            if (t is "n" or "v" or "vt" or "vi")
                return true;
        }
        return false;
    }

    public static string SelectPosBriefMeaning(
        WordEntry entry,
        string? inferredPos,
        bool isParticipleSurface)
    {
        if (string.IsNullOrEmpty(inferredPos))
            return entry.Brief;

        if (entry.PosBriefs != null)
        {
            string key = inferredPos switch
            {
                "n" => "n",
                "v" => "v",
                "adj" => "a",
                "adv" => "r",
                _ => ""
            };
            if (!string.IsNullOrEmpty(key) && entry.PosBriefs.TryGetValue(key, out var direct) && !string.IsNullOrEmpty(direct))
                return direct;
            if (isParticipleSurface && inferredPos == "adj" && entry.PosBriefs.TryGetValue("v", out var verbBrief) && !string.IsNullOrEmpty(verbBrief))
                return verbBrief;
        }

        // Fallback: split fullMeaning by ';' / '；' and match POS prefix
        var segments = entry.Full.Split([';', '；'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (segments.Length <= 1)
            return entry.Brief;

        string? TryPos(string target)
        {
            foreach (var seg in segments)
            {
                var m = Regex.Match(seg, @"^(n|v|vt|vi|a|adj|ad|adv)\.\s*(.+)$", RegexOptions.IgnoreCase);
                if (!m.Success)
                    continue;
                string tag = m.Groups[1].Value.ToLowerInvariant();
                string normalized = tag switch
                {
                    "n" => "n",
                    "v" or "vt" or "vi" => "v",
                    "a" or "adj" => "adj",
                    "ad" or "adv" => "adv",
                    _ => ""
                };
                if (normalized == target)
                {
                    string body = m.Groups[2].Value.Trim();
                    string firstGloss = body.Split([',', '，', '；', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)[0];
                    if (!string.IsNullOrEmpty(firstGloss))
                        return firstGloss;
                }
            }
            return null;
        }

        var exact = TryPos(inferredPos);
        if (exact != null)
            return exact;
        if (isParticipleSurface && inferredPos == "adj")
        {
            var verbFallback = TryPos("v");
            if (verbFallback != null)
                return verbFallback;
        }
        return entry.Brief;
    }
}
