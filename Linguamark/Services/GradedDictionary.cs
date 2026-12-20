using System.Text.Json;
using System.Text.RegularExpressions;
using Linguamark.Models;

namespace Linguamark.Services;

/// <summary>
/// Graded English-Chinese vocabulary dictionary with morphological lemmatization
/// and multi-word / separable phrasal verb matching, ported from LinguaMark's src/shared/dictionary.ts.
/// </summary>
public sealed class GradedDictionary
{
    private readonly HashSet<string> _coreSet = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _irregulars = new(StringComparer.Ordinal);
    private readonly Dictionary<string, WordEntry> _words = new(StringComparer.Ordinal);
    private readonly Dictionary<string, PhraseEntry> _phrases = new(StringComparer.Ordinal);
    private readonly HashSet<string> _phraseHeadSet = new(StringComparer.Ordinal);
    private int _maxPhraseWords = 5;

    public bool IsLoaded { get; private set; }
    public int WordCount => _words.Count;
    public int PhraseCount => _phrases.Count;
    public int CoreCount => _coreSet.Count;

    private static readonly HashSet<string> FixedParticipleStarters = new(StringComparer.Ordinal)
    {
        "accustomed", "armed", "based", "broken", "closed", "committed",
        "compared", "compelling", "dedicated", "developed", "developing",
        "devoted", "existing", "exposed", "following", "growing", "helping",
        "hidden", "known", "leading", "living", "lost", "missing", "open",
        "operating", "opposed", "related", "remaining", "supposed",
        "underlying", "united", "used", "working"
    };

    private static readonly HashSet<string> PassiveAux = new(StringComparer.Ordinal)
    {
        "am", "is", "are", "was", "were", "be", "been", "being", "have", "has", "had"
    };

    private static readonly HashSet<string> VerbFollowers = new(StringComparer.Ordinal)
    {
        "a", "an", "the", "up", "down", "in", "out", "on", "off", "over",
        "away", "back", "into", "onto", "to", "for", "with", "without",
        "from", "at", "by", "of", "about", "across", "after", "against",
        "along", "around", "aside", "apart", "through", "together", "under",
        "upon", "aback", "short", "flat", "open", "clear", "sight", "track",
        "tabs", "place", "part", "care", "stock", "effect", "root", "shape",
        "turns", "advantage", "account", "charge", "control", "hold", "note",
        "pride", "way", "rise", "birth", "voice", "ends", "sense", "headway",
        "waves", "it", "him", "her", "them", "us", "me", "you", "his",
        "their", "my", "our", "your", "its"
    };

    private static readonly HashSet<string> SeparablePronouns = new(StringComparer.Ordinal)
    {
        "it", "them", "him", "her", "me", "us", "you", "this", "that", "these", "those"
    };

    private static readonly HashSet<string> SeparableParticles = new(StringComparer.Ordinal)
    {
        "up", "down", "out", "in", "off", "on", "over", "away", "back",
        "apart", "aside", "around", "through", "across", "forward"
    };

    private static readonly HashSet<string> PrepositionLikeParticles = new(StringComparer.Ordinal)
    {
        "in", "on", "over", "through", "across", "around", "off"
    };

    private static readonly HashSet<string> AfterParticleClauseWords = new(StringComparer.Ordinal)
    {
        "and", "or", "but", "so", "then", "now", "again", "too", "later",
        "soon", "today", "tonight", "tomorrow", "yesterday", "first", "instead",
        "anyway", "already", "yet", "quickly", "slowly", "completely",
        "immediately", "as", "because", "when", "if", "before", "after",
        "until", "while", "to", "for", "with", "at", "from", "by"
    };

    public void LoadFromFile(string jsonPath)
    {
        using var stream = File.OpenRead(jsonPath);
        using var doc = JsonDocument.Parse(stream);
        var root = doc.RootElement;

        _coreSet.Clear();
        _irregulars.Clear();
        _words.Clear();
        _phrases.Clear();
        _phraseHeadSet.Clear();

        if (root.TryGetProperty("core", out var coreElem) && coreElem.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in coreElem.EnumerateArray())
            {
                var w = item.GetString();
                if (!string.IsNullOrWhiteSpace(w))
                    _coreSet.Add(w.ToLowerInvariant());
            }
        }

        if (root.TryGetProperty("irregulars", out var irregElem) && irregElem.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in irregElem.EnumerateObject())
            {
                var val = prop.Value.GetString();
                if (!string.IsNullOrWhiteSpace(val))
                    _irregulars[prop.Name] = val;
            }
        }

        if (root.TryGetProperty("words", out var wordsElem) && wordsElem.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in wordsElem.EnumerateObject())
            {
                var entry = DecodeWordEntry(prop.Value);
                if (entry != null)
                    _words[prop.Name] = entry;
            }
        }

        int maxLen = 2;
        if (root.TryGetProperty("phrases", out var phrasesElem) && phrasesElem.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in phrasesElem.EnumerateObject())
            {
                var entry = DecodePhraseEntry(prop.Value);
                if (entry != null)
                {
                    _phrases[prop.Name] = entry;
                    var parts = prop.Name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length > 0)
                        _phraseHeadSet.Add(parts[0]);
                    if (parts.Length > maxLen)
                        maxLen = parts.Length;
                }
            }
        }

        _maxPhraseWords = Math.Min(6, maxLen);
        IsLoaded = true;
    }

    private static WordEntry? DecodeWordEntry(JsonElement el)
    {
        if (el.ValueKind == JsonValueKind.String)
        {
            string s = el.GetString() ?? "";
            return new WordEntry(s, s, VocabTier.Gre);
        }

        if (el.ValueKind == JsonValueKind.Array && el.GetArrayLength() >= 3)
        {
            string brief = el[0].GetString() ?? "";
            string full = el[1].GetString() ?? "";
            if (string.IsNullOrEmpty(full)) full = brief;

            VocabTier tier = VocabTier.Gre;
            if (el[2].ValueKind == JsonValueKind.Number && el[2].TryGetInt32(out int num))
            {
                tier = num switch
                {
                    1 => VocabTier.Cet4,
                    2 => VocabTier.Cet6,
                    3 => VocabTier.Ielts,
                    4 => VocabTier.Gre,
                    _ => VocabTier.Gre
                };
            }

            string? phonetic = el.GetArrayLength() >= 4 && el[3].ValueKind == JsonValueKind.String
                ? el[3].GetString()
                : null;
            if (string.IsNullOrEmpty(phonetic)) phonetic = null;

            Dictionary<string, string>? posBriefs = null;
            if (el.GetArrayLength() >= 5 && el[4].ValueKind == JsonValueKind.Object)
            {
                posBriefs = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var p in el[4].EnumerateObject())
                {
                    var val = p.Value.GetString();
                    if (!string.IsNullOrEmpty(val))
                        posBriefs[p.Name] = val;
                }
            }

            return new WordEntry(brief, full, tier, phonetic, posBriefs);
        }

        return null;
    }

    private static PhraseEntry? DecodePhraseEntry(JsonElement el)
    {
        if (el.ValueKind == JsonValueKind.String)
        {
            string s = el.GetString() ?? "";
            return new PhraseEntry(s, s);
        }
        if (el.ValueKind == JsonValueKind.Array && el.GetArrayLength() >= 1)
        {
            string brief = el[0].GetString() ?? "";
            string full = el.GetArrayLength() >= 2 ? (el[1].GetString() ?? brief) : brief;
            return new PhraseEntry(brief, full);
        }
        return null;
    }

    public bool HasExactEntry(string word) => _words.ContainsKey(word.ToLowerInvariant());
    public bool IsKnownLemma(string candidate) => _coreSet.Contains(candidate) || _words.ContainsKey(candidate);

    public string Lemmatize(string rawWord)
    {
        string lower = Regex.Replace(rawWord.Trim().ToLowerInvariant(), @"\s+", " ");
        if (string.IsNullOrEmpty(lower) || lower.Length <= 2)
            return lower;

        if (lower.Contains(' '))
        {
            if (_phrases.ContainsKey(lower))
                return lower;

            var parts = lower.Split(' ');
            int start = 0;
            while (parts.Length - start > 2 && PassiveAux.Contains(parts[start]))
            {
                start++;
                string stripped = string.Join(' ', parts[start..]);
                if (_phrases.ContainsKey(stripped))
                    return stripped;
            }
            var activeParts = parts[start..];
            if (activeParts.Length >= 2 && activeParts.Length <= 6)
            {
                string headLemma = Lemmatize(activeParts[0]);
                string headCand = string.Join(' ', new[] { headLemma }.Concat(activeParts[1..]));
                if (_phrases.ContainsKey(headCand))
                    return headCand;

                string tailLemma = Lemmatize(activeParts[^1]);
                string tailCand = string.Join(' ', activeParts[..^1].Append(tailLemma));
                if (_phrases.ContainsKey(tailCand))
                    return tailCand;

                string bothCand = string.Join(' ', new[] { headLemma }.Concat(activeParts[1..^1]).Append(tailLemma));
                if (_phrases.ContainsKey(bothCand))
                    return bothCand;

                if (headLemma != activeParts[0] &&
                    !FixedParticipleStarters.Contains(activeParts[0]) &&
                    (VerbFollowers.Contains(activeParts[1]) || _irregulars.ContainsKey(activeParts[0])))
                {
                    return headCand;
                }
            }
            return string.Join(' ', activeParts);
        }

        if (_irregulars.TryGetValue(lower, out var irreg))
            return irreg;

        if (_coreSet.Contains(lower))
            return lower;

        var nonAgentCandidates = new List<string>();
        var erCandidates = new List<string>();

        if (lower.EndsWith("ies", StringComparison.Ordinal) && lower.Length > 4)
            nonAgentCandidates.AddRange(OrderIesCandidates(lower[..^3] + "y", lower[..^1]));

        if (lower.EndsWith("ied", StringComparison.Ordinal) && lower.Length > 4)
            nonAgentCandidates.Add(lower[..^3] + "y");

        if (lower.EndsWith("ves", StringComparison.Ordinal) && lower.Length > 4)
        {
            nonAgentCandidates.Add(lower[..^3] + "f");
            nonAgentCandidates.Add(lower[..^3] + "fe");
        }

        if (lower.EndsWith("es", StringComparison.Ordinal) && lower.Length > 3)
        {
            nonAgentCandidates.Add(lower[..^1]);
            nonAgentCandidates.Add(lower[..^2]);
        }

        if (lower.EndsWith('s') &&
            !lower.EndsWith("ss", StringComparison.Ordinal) &&
            !lower.EndsWith("us", StringComparison.Ordinal) &&
            !lower.EndsWith("is", StringComparison.Ordinal) &&
            lower.Length > 3)
        {
            nonAgentCandidates.Add(lower[..^1]);
        }

        if (lower.EndsWith("ing", StringComparison.Ordinal) && lower.Length > 5)
        {
            string stem = lower[..^3];
            nonAgentCandidates.Add(stem);
            nonAgentCandidates.Add(stem + "e");
            if (stem.Length >= 3 && stem[^1] == stem[^2])
                nonAgentCandidates.Add(stem[..^1]);
        }

        if (lower.EndsWith("ed", StringComparison.Ordinal) && lower.Length > 4)
        {
            string stem = lower[..^2];
            nonAgentCandidates.Add(lower[..^1]);
            nonAgentCandidates.Add(stem);
            if (stem.Length >= 3 && stem[^1] == stem[^2])
                nonAgentCandidates.Add(stem[..^1]);
        }

        if (lower.EndsWith("ily", StringComparison.Ordinal) && lower.Length > 5)
            nonAgentCandidates.Add(lower[..^3] + "y");

        if (lower.EndsWith("ly", StringComparison.Ordinal) && lower.Length > 4)
        {
            nonAgentCandidates.Add(lower[..^2]);
            nonAgentCandidates.Add(lower[..^2] + "e");
            if (lower.EndsWith("ally", StringComparison.Ordinal) && lower.Length > 6)
                nonAgentCandidates.Add(lower[..^4] + "ic");
        }

        if (lower.EndsWith("er", StringComparison.Ordinal) && lower.Length > 4)
        {
            string stem = lower[..^2];
            erCandidates.Add(stem);
            erCandidates.Add(stem + "e");
            if (stem.EndsWith('i'))
                erCandidates.Add(stem[..^1] + "y");
        }

        if (lower.EndsWith("est", StringComparison.Ordinal) && lower.Length > 5)
        {
            string stem = lower[..^3];
            erCandidates.Add(stem);
            erCandidates.Add(stem + "e");
            if (stem.EndsWith('i'))
                erCandidates.Add(stem[..^1] + "y");
        }

        _words.TryGetValue(lower, out var existingSelf);
        bool isExplicitIngNounOrAdj = existingSelf != null &&
            (lower.EndsWith("ing", StringComparison.Ordinal) || lower.EndsWith("ings", StringComparison.Ordinal)) &&
            Regex.IsMatch(existingSelf.Full, @"^(?:n|a|adj)\.", RegexOptions.IgnoreCase);
        bool isExplicitHyphenated = existingSelf != null && lower.Contains('-');

        var activeCandidates = existingSelf != null
            ? (isExplicitIngNounOrAdj || isExplicitHyphenated ? [] : nonAgentCandidates)
            : nonAgentCandidates.Concat(erCandidates).ToList();

        foreach (var cand in activeCandidates)
        {
            if (_coreSet.Contains(cand))
                return cand;
        }

        if (existingSelf != null)
        {
            int selfRank = (int)existingSelf.Level;
            foreach (var cand in activeCandidates)
            {
                if (_words.TryGetValue(cand, out var candEntry) && (int)candEntry.Level <= selfRank)
                    return cand;
            }
            return lower;
        }

        foreach (var cand in activeCandidates)
        {
            if (_irregulars.TryGetValue(cand, out var candIrreg))
                return candIrreg;
            if (IsKnownLemma(cand))
                return cand;
        }

        return lower;
    }

    private IEnumerable<string> OrderIesCandidates(string yForm, string ieForm)
    {
        if (!_words.TryGetValue(yForm, out var yEntry) || !_words.TryGetValue(ieForm, out var ieEntry))
            return [yForm];

        double Score(WordEntry e)
        {
            double s = (int)e.Level;
            if (e.Brief == e.Full && e.Level == VocabTier.Gre)
                s += 0.5;
            if (!PosTagger.CanTakeInflectionS(e.Full))
                s += 10;
            return s;
        }

        return Score(yEntry) < Score(ieEntry) ? [yForm, ieForm] : [ieForm, yForm];
    }

    public (int Length, MatchedWordInfo Info)? MatchPhraseAt(
        IReadOnlyList<Token> tokens,
        int startIndex,
        Func<int, int, string> surfaceSliceFn,
        VocabLevel vocabLevel,
        bool enablePhraseRecognition)
    {
        if (!enablePhraseRecognition || (int)vocabLevel >= 99)
            return null;

        if (startIndex < 0 || startIndex >= tokens.Count)
            return null;

        var first = tokens[startIndex];
        if (!_phraseHeadSet.Contains(first.Lower) && !_phraseHeadSet.Contains(first.Lemma))
            return null;

        int maxLen = Math.Min(_maxPhraseWords, tokens.Count - startIndex);
        if (maxLen < 2)
            return null;

        for (int len = maxLen; len >= 2; len--)
        {
            var slice = tokens.Skip(startIndex).Take(len).ToArray();
            string exactKey = string.Join(' ', slice.Select(t => t.Lower));
            string headLemmaKey = string.Join(' ', new[] { slice[0].Lemma }.Concat(slice.Skip(1).Select(t => t.Lower)));
            string tailLemmaKey = string.Join(' ', slice.Take(len - 1).Select(t => t.Lower).Append(slice[^1].Lemma));

            string? matchedKey = null;
            PhraseEntry? phrase = null;

            if (_phrases.TryGetValue(exactKey, out phrase))
                matchedKey = exactKey;
            else if (_phrases.TryGetValue(headLemmaKey, out phrase))
                matchedKey = headLemmaKey;
            else if (_phrases.TryGetValue(tailLemmaKey, out phrase))
                matchedKey = tailLemmaKey;

            if (matchedKey != null && phrase != null)
            {
                return (len, new MatchedWordInfo(
                    matchedKey,
                    surfaceSliceFn(startIndex, startIndex + len - 1),
                    phrase.Brief,
                    phrase.Full,
                    VocabTier.Phrase,
                    null,
                    IsPhrase: true
                ));
            }
        }

        // Separable phrasal verbs with 1 intervening object pronoun (e.g. "turn it down" -> "turn down")
        if (tokens.Count - startIndex >= 3)
        {
            var t0 = tokens[startIndex];
            var t1 = tokens[startIndex + 1];
            var t2 = tokens[startIndex + 2];
            var t3 = startIndex + 3 < tokens.Count ? tokens[startIndex + 3] : null;

            bool particleStartsObject = t3 != null &&
                PrepositionLikeParticles.Contains(t2.Lower) &&
                !AfterParticleClauseWords.Contains(t3.Lower);

            if (SeparablePronouns.Contains(t1.Lower) &&
                SeparableParticles.Contains(t2.Lower) &&
                !particleStartsObject)
            {
                string sepExact = $"{t0.Lower} {t2.Lower}";
                string sepLemma = $"{t0.Lemma} {t2.Lower}";

                string? matchedKey = null;
                PhraseEntry? phrase = null;

                if (_phrases.TryGetValue(sepExact, out phrase))
                    matchedKey = sepExact;
                else if (_phrases.TryGetValue(sepLemma, out phrase))
                    matchedKey = sepLemma;

                if (matchedKey != null && phrase != null)
                {
                    return (3, new MatchedWordInfo(
                        matchedKey,
                        surfaceSliceFn(startIndex, startIndex + 2),
                        phrase.Brief,
                        phrase.Full,
                        VocabTier.Phrase,
                        null,
                        IsPhrase: true
                    ));
                }
            }
        }

        return null;
    }

    public MatchedWordInfo? MatchToken(
        string surface,
        VocabLevel vocabLevel,
        bool isMidSentenceCapitalized,
        string? inferredPos)
    {
        if (surface.Length < 3)
            return null;

        bool isAcronym = surface.Length >= 2 && surface == surface.ToUpperInvariant();
        if (isAcronym)
            return null;

        if (Regex.IsMatch(surface, @"[a-z][A-Z]"))
            return null;

        if (isMidSentenceCapitalized)
            return null;

        int threshold = (int)vocabLevel;
        if (threshold >= 99)
            return null;

        string lemma = Lemmatize(surface);
        if (_coreSet.Contains(lemma))
            return null;

        if (_words.TryGetValue(lemma, out var dictEntry))
        {
            int rank = (int)dictEntry.Level;
            if (rank > threshold)
            {
                bool isParticipleSurface = Regex.IsMatch(surface, @"(?:ed|ing)$", RegexOptions.IgnoreCase)
                    && !string.Equals(surface, lemma, StringComparison.OrdinalIgnoreCase);

                string posBrief = PosTagger.SelectPosBriefMeaning(dictEntry, inferredPos, isParticipleSurface);
                return new MatchedWordInfo(
                    lemma,
                    surface,
                    posBrief,
                    dictEntry.Full,
                    dictEntry.Level,
                    dictEntry.Phonetic,
                    IsPhrase: false
                );
            }
        }

        return null;
    }
}
