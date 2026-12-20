using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Linguamark.Models;

namespace Linguamark.Services;

/// <summary>
/// Analyzes English articles by splitting into paragraphs and sentences, tokenizing,
/// filtering proper nouns (names, places, brands, etc.), matching phrases and graded vocabulary,
/// optionally translating OOV (out-of-vocabulary) words via the free network translator,
/// and inserting inline Chinese translations (no AI required).
/// </summary>
public sealed partial class ArticleAnalyzer
{
    private readonly GradedDictionary _dict;
    private readonly FreeTranslator? _translator;

    private static readonly HashSet<string> TitlePrefixes = new(StringComparer.OrdinalIgnoreCase)
    {
        "mr", "mrs", "ms", "miss", "mx", "dr", "prof", "professor", "president",
        "senator", "governor", "mayor", "minister", "king", "queen", "prince",
        "princess", "duke", "lord", "lady", "sir", "saint", "st", "mt", "mount",
        "lake", "river", "cape", "general", "colonel", "captain", "judge"
    };

    [GeneratedRegex(@"[A-Za-z]+(?:(?:['’]|-)[A-Za-z]+)*")]
    private static partial Regex WordRegex();

    [GeneratedRegex(@"(?:n['’]t|['’](?:re|ve|ll|d|m))$", RegexOptions.IgnoreCase)]
    private static partial Regex ContractionRegex();

    [GeneratedRegex(@"['’]s$", RegexOptions.IgnoreCase)]
    private static partial Regex PossessiveRegex();

    public ArticleAnalyzer(GradedDictionary dict, FreeTranslator? translator = null)
    {
        _dict = dict;
        _translator = translator;
    }

    public Task<AnalysisResult> AnalyzeAsync(string articleText, AnalyzerOptions options)
    {
        return AnalyzeInternalAsync(articleText, options);
    }

    public AnalysisResult Analyze(string articleText, AnalyzerOptions options)
    {
        return AnalyzeInternalAsync(articleText, options).GetAwaiter().GetResult();
    }

    private sealed record ParagraphData(
        string Line,
        bool IsProcessable,
        List<Token> Tokens,
        List<(int Start, int End, string Text)> Sentences
    );

    private sealed record OovCandidate(
        int ParagraphIndex,
        int StartOffset,
        int EndOffset,
        string Surface,
        string Lemma,
        string Sentence
    );

    private async Task<AnalysisResult> AnalyzeInternalAsync(string articleText, AnalyzerOptions options)
    {
        if (!_dict.IsLoaded)
            throw new InvalidOperationException("Dictionary is not loaded.");

        string normalized = articleText.Replace("\r\n", "\n").Replace('\r', '\n');
        var lines = normalized.Split('\n');

        // Pass 1: Tokenize all paragraphs and collect mid-sentence capitalized proper nouns across the whole article
        var paragraphs = new List<ParagraphData>(lines.Length);
        var articleProperNouns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int totalWords = 0;

        foreach (var line in lines)
        {
            if (string.IsNullOrWhiteSpace(line) || !IsMostlyLatinText(line))
            {
                paragraphs.Add(new ParagraphData(line, false, [], []));
                continue;
            }

            var tokens = Tokenize(line);
            totalWords += tokens.Count;
            var sentences = SplitSentenceSpans(line);

            if (options.CheckMidSentenceProperNouns)
            {
                CollectMidSentenceProperNouns(line, tokens, sentences, articleProperNouns);
            }

            paragraphs.Add(new ParagraphData(line, true, tokens, sentences));
        }

        // Pass 2: Scan local dictionary matches and collect OOV (out-of-vocabulary) non-proper-noun candidates
        var perParagraphOccurrences = new List<List<WordOccurrence>>(paragraphs.Count);
        var oovCandidates = new List<OovCandidate>();

        for (int pIdx = 0; pIdx < paragraphs.Count; pIdx++)
        {
            var p = paragraphs[pIdx];
            if (!p.IsProcessable)
            {
                perParagraphOccurrences.Add([]);
                continue;
            }

            var scanned = ScanParagraph(pIdx, p.Line, p.Tokens, p.Sentences, options, articleProperNouns, oovCandidates);
            perParagraphOccurrences.Add(scanned);
        }

        // Pass 3: Translate OOV candidates via free network endpoint when enabled
        int onlineTranslatedCount = 0;
        if (options.EnableOnlineFallback && _translator != null && (int)options.Level < 99 && oovCandidates.Count > 0)
        {
            var wordsToQuery = oovCandidates
                .Select(c => c.Lemma)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            var onlineMap = await _translator.TranslateBatchAsync(wordsToQuery);
            foreach (var cand in oovCandidates)
            {
                if (onlineMap.TryGetValue(cand.Lemma, out var zh) && !string.IsNullOrWhiteSpace(zh))
                {
                    var info = new MatchedWordInfo(
                        cand.Lemma,
                        cand.Surface,
                        zh,
                        zh,
                        VocabTier.Online,
                        null,
                        IsPhrase: false,
                        IsManualLearning: false,
                        IsOnlineTranslated: true
                    );
                    perParagraphOccurrences[cand.ParagraphIndex].Add(
                        new WordOccurrence(cand.StartOffset, cand.EndOffset, info, cand.Sentence));
                    onlineTranslatedCount++;
                }
            }

            // Re-sort occurrences in reading order for paragraphs that received online matches
            foreach (var list in perParagraphOccurrences)
            {
                if (list.Count > 1)
                    list.Sort((a, b) => a.StartOffset.CompareTo(b.StartOffset));
            }
        }

        // Pass 4: Dedupe, apply density control, and render output
        var allOccurrences = new List<WordOccurrence>();
        var insertedGlosses = new List<WordOccurrence>();
        var outputLines = new List<string>(paragraphs.Count);

        for (int pIdx = 0; pIdx < paragraphs.Count; pIdx++)
        {
            var p = paragraphs[pIdx];
            if (!p.IsProcessable)
            {
                outputLines.Add(options.Format == OutputFormat.Html && !string.IsNullOrWhiteSpace(p.Line)
                    ? $"<p>{WebUtility.HtmlEncode(p.Line)}</p>"
                    : p.Line);
                continue;
            }

            var scanned = perParagraphOccurrences[pIdx];
            allOccurrences.AddRange(scanned);

            IReadOnlyList<WordOccurrence> toInsert;
            if (options.DedupePerParagraph)
            {
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var firstOccurrences = new List<WordOccurrence>();
                foreach (var occ in scanned)
                {
                    if (seen.Add(occ.Info.Lemma))
                        firstOccurrences.Add(occ);
                }
                toInsert = SelectGlossesByDensity(firstOccurrences, options.Density, p.Tokens.Count);
            }
            else
            {
                toInsert = SelectGlossesByDensity(scanned, options.Density, p.Tokens.Count);
            }

            insertedGlosses.AddRange(toInsert);
            outputLines.Add(RenderAnnotatedParagraph(p.Line, toInsert, options));
        }

        string annotatedBody = options.Format == OutputFormat.Html
            ? WrapHtmlDocument(string.Join("\n", outputLines), insertedGlosses, options)
            : AppendVocabSummaryIfRequested(string.Join("\n", outputLines), insertedGlosses, options);

        return new AnalysisResult(annotatedBody, allOccurrences, insertedGlosses, totalWords, onlineTranslatedCount);
    }

    private static void CollectMidSentenceProperNouns(
        string paragraph,
        List<Token> tokens,
        List<(int Start, int End, string Text)> sentences,
        HashSet<string> articleProperNouns)
    {
        for (int i = 0; i < tokens.Count; i++)
        {
            var tok = tokens[i];
            if (!IsCapitalizedWord(tok.Surface))
                continue;

            var sentSpan = FindSentenceSpan(sentences, tok.StartOffset);
            bool isMidSentence = false;
            if (sentSpan != null)
            {
                string prefix = paragraph[sentSpan.Value.Start..tok.StartOffset].Trim();
                if (Regex.IsMatch(prefix, @"[A-Za-z0-9]"))
                    isMidSentence = true;
            }

            bool precededByTitle = i > 0 && TitlePrefixes.Contains(tokens[i - 1].Lower);
            if (isMidSentence || precededByTitle)
            {
                articleProperNouns.Add(tok.Lower);
                if (!string.IsNullOrEmpty(tok.Lemma))
                    articleProperNouns.Add(tok.Lemma);
            }
        }
    }

    private static bool IsCapitalizedWord(string surface) =>
        surface.Length >= 2 && char.IsUpper(surface[0]) && surface.Skip(1).All(char.IsLower);

    private static bool IsLikelyProperNoun(
        string paragraph,
        Token tok,
        Token? prevTok,
        (int Start, int End, string Text)? sentSpan,
        bool checkMidSentenceProperNouns,
        HashSet<string> articleProperNouns,
        bool existsInLocalDict)
    {
        // All-caps acronyms (e.g. NASA, API, UNESCO) or mixed camelCase (e.g. iPhone, GitHub)
        if (tok.Surface.Length >= 2 && tok.Surface == tok.Surface.ToUpperInvariant())
            return true;
        if (Regex.IsMatch(tok.Surface, @"[a-z][A-Z]"))
            return true;

        if (!checkMidSentenceProperNouns)
            return false;

        // Recognized mid-sentence elsewhere in the article (e.g., "Tokyo" or "Shakespeare")
        if (articleProperNouns.Contains(tok.Lower) || articleProperNouns.Contains(tok.Lemma))
        {
            if (IsCapitalizedWord(tok.Surface))
                return true;
        }

        // Immediately follows an honorific / geographic title prefix (e.g., "Mr. Smith", "Mount Fuji")
        if (prevTok != null && TitlePrefixes.Contains(prevTok.Lower) && char.IsUpper(tok.Surface[0]))
            return true;

        // Capitalized word mid-sentence (same rule as LinguaMark extension)
        if (IsCapitalizedWord(tok.Surface) && sentSpan != null)
        {
            string prefix = paragraph[sentSpan.Value.Start..tok.StartOffset].Trim();
            if (Regex.IsMatch(prefix, @"[A-Za-z0-9]"))
                return true;
        }

        // Extra guard for OOV (not in local dict): even at sentence start, capitalized unknown words
        // are overwhelmingly proper nouns (people, places, companies, etc.)
        if (!existsInLocalDict && char.IsUpper(tok.Surface[0]))
            return true;

        return false;
    }

    private List<Token> Tokenize(string text)
    {
        var tokens = new List<Token>();

        void PushSimpleToken(string rawTok, int rawStart)
        {
            bool isContraction = ContractionRegex().IsMatch(rawTok);
            bool isPossessive = !isContraction && PossessiveRegex().IsMatch(rawTok);
            string surface = isPossessive ? rawTok[..^2] : rawTok;
            int endOffset = isPossessive ? rawStart + rawTok.Length - 2 : rawStart + rawTok.Length;
            string lower = surface.ToLowerInvariant();
            string lemma = isContraction || lower.Length <= 2 ? lower : _dict.Lemmatize(lower);
            tokens.Add(new Token(surface, lower, lemma, rawStart, endOffset, isContraction));
        }

        foreach (Match m in WordRegex().Matches(text))
        {
            string token = m.Value;
            if (m.Index > 0 && (text[m.Index - 1] == '@' || text[m.Index - 1] == '#'))
                continue;

            if (token.Contains('-'))
            {
                bool isPossessive = PossessiveRegex().IsMatch(token);
                string compoundSurface = isPossessive ? token[..^2] : token;
                string compoundLower = compoundSurface.ToLowerInvariant();
                if (_dict.HasExactEntry(compoundLower))
                {
                    int endOffset = isPossessive ? m.Index + token.Length - 2 : m.Index + token.Length;
                    tokens.Add(new Token(compoundSurface, compoundLower, compoundLower, m.Index, endOffset, false));
                    continue;
                }

                int offset = m.Index;
                foreach (var part in token.Split('-'))
                {
                    if (part.Length > 0)
                        PushSimpleToken(part, offset);
                    offset += part.Length + 1;
                }
                continue;
            }

            PushSimpleToken(token, m.Index);
        }

        return tokens;
    }

    private static List<(int Start, int End, string Text)> SplitSentenceSpans(string text)
    {
        var spans = new List<(int Start, int End, string Text)>();
        int start = 0;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c is '.' or '!' or '?' or ';' or '。' or '！' or '？')
            {
                // Avoid splitting common title abbreviations like "Mr.", "Dr.", "St.", "Mt."
                if (c == '.' && i > 0)
                {
                    int wStart = i - 1;
                    while (wStart >= 0 && char.IsLetter(text[wStart]))
                        wStart--;
                    string prevWord = text[(wStart + 1)..i];
                    if (TitlePrefixes.Contains(prevWord))
                        continue;
                }

                int end = i + 1;
                string s = text[start..end].Trim();
                if (!string.IsNullOrEmpty(s))
                    spans.Add((start, end, s));
                start = end;
            }
        }
        if (start < text.Length)
        {
            string s = text[start..].Trim();
            if (!string.IsNullOrEmpty(s))
                spans.Add((start, text.Length, s));
        }
        return spans;
    }

    private static (int Start, int End, string Text)? FindSentenceSpan(
        List<(int Start, int End, string Text)> spans, int pos)
    {
        foreach (var sp in spans)
        {
            if (pos >= sp.Start && pos < sp.End)
                return sp;
        }
        return spans.Count > 0 ? spans[0] : null;
    }

    private List<WordOccurrence> ScanParagraph(
        int paragraphIndex,
        string paragraph,
        List<Token> tokens,
        List<(int Start, int End, string Text)> sentences,
        AnalyzerOptions options,
        HashSet<string> articleProperNouns,
        List<OovCandidate> oovCandidates)
    {
        var occurrences = new List<WordOccurrence>();
        int idx = 0;

        while (idx < tokens.Count)
        {
            var tok = tokens[idx];
            var prevTok = idx > 0 ? tokens[idx - 1] : null;
            var sentSpan = FindSentenceSpan(sentences, tok.StartOffset);
            string sentenceText = sentSpan != null
                ? Regex.Replace(sentSpan.Value.Text, @"\s+", " ").Trim()
                : Regex.Replace(paragraph, @"\s+", " ").Trim();

            // 1. Try multi-word phrase/idiom match across contiguous whitespace-only tokens
            if (!tok.IsContraction)
            {
                int maxContigEnd = idx;
                while (maxContigEnd + 1 < tokens.Count &&
                       maxContigEnd - idx < 5 &&
                       !tokens[maxContigEnd + 1].IsContraction &&
                       string.IsNullOrWhiteSpace(paragraph[tokens[maxContigEnd].EndOffset..tokens[maxContigEnd + 1].StartOffset]))
                {
                    maxContigEnd++;
                }

                if (maxContigEnd > idx)
                {
                    var contigSlice = tokens.GetRange(idx, maxContigEnd - idx + 1);
                    var phraseHit = _dict.MatchPhraseAt(
                        contigSlice,
                        0,
                        (sIdx, eIdx) => paragraph[contigSlice[sIdx].StartOffset..contigSlice[eIdx].EndOffset],
                        options.Level,
                        options.EnablePhraseRecognition);

                    if (phraseHit != null)
                    {
                        var endTok = contigSlice[phraseHit.Value.Length - 1];
                        occurrences.Add(new WordOccurrence(
                            tok.StartOffset,
                            endTok.EndOffset,
                            phraseHit.Value.Info,
                            sentenceText));
                        idx += phraseHit.Value.Length;
                        continue;
                    }
                }
            }

            // 2. Single-word graded vocabulary matching (with proper noun filtering + OOV collection)
            if (!tok.IsContraction &&
                tok.Surface.Length >= 3 &&
                !tok.Surface.Contains('\'') &&
                !tok.Surface.Contains('’'))
            {
                bool existsInDict = _dict.IsKnownLemma(tok.Lemma) || _dict.HasExactEntry(tok.Lower);
                bool isProperNoun = IsLikelyProperNoun(
                    paragraph, tok, prevTok, sentSpan, options.CheckMidSentenceProperNouns, articleProperNouns, existsInDict);

                if (!isProperNoun)
                {
                    string? inferredPos = PosTagger.InferTokenPos(tokens, idx, paragraph);
                    var matched = _dict.MatchToken(tok.Surface, options.Level, false, inferredPos);
                    if (matched != null)
                    {
                        occurrences.Add(new WordOccurrence(
                            tok.StartOffset,
                            tok.EndOffset,
                            matched,
                            sentenceText));
                    }
                    else if (!existsInDict && options.EnableOnlineFallback && (int)options.Level < 99)
                    {
                        // Queue non-proper-noun OOV word for free online translation
                        oovCandidates.Add(new OovCandidate(
                            paragraphIndex,
                            tok.StartOffset,
                            tok.EndOffset,
                            tok.Surface,
                            tok.Lemma,
                            sentenceText));
                    }
                }
            }

            idx++;
        }

        return occurrences;
    }

    private static IReadOnlyList<WordOccurrence> SelectGlossesByDensity(
        IReadOnlyList<WordOccurrence> firstOccurrences,
        GlossDensity density,
        int wordCount)
    {
        if (density == GlossDensity.Off)
            return [];
        if (density != GlossDensity.Sparse)
            return firstOccurrences;

        int budget = Math.Max(2, (int)Math.Ceiling(wordCount / 15.0));
        if (firstOccurrences.Count <= budget)
            return firstOccurrences;

        static double Priority(WordOccurrence occ)
        {
            if (occ.Info.IsPhrase) return 1;
            if (occ.Info.IsOnlineTranslated) return 1.5;
            return occ.Info.Level switch
            {
                VocabTier.Gre => 2,
                VocabTier.Ielts => 3,
                VocabTier.Cet6 => 4,
                VocabTier.Cet4 => 5,
                VocabTier.Core => 6,
                _ => 5
            };
        }

        return firstOccurrences
            .Select((occ, idx) => (occ, idx, pr: Priority(occ)))
            .OrderBy(x => x.pr)
            .ThenBy(x => x.idx)
            .Take(budget)
            .OrderBy(x => x.idx)
            .Select(x => x.occ)
            .ToList();
    }

    private static string RenderAnnotatedParagraph(
        string paragraph,
        IReadOnlyList<WordOccurrence> glosses,
        AnalyzerOptions options)
    {
        if (glosses.Count == 0)
        {
            return options.Format == OutputFormat.Html
                ? $"<p>{WebUtility.HtmlEncode(paragraph)}</p>"
                : paragraph;
        }

        var ordered = glosses.OrderBy(g => g.StartOffset).ToList();
        var sb = new StringBuilder();
        int cursor = 0;

        foreach (var occ in ordered)
        {
            if (occ.StartOffset < cursor)
                continue;

            string before = paragraph[cursor..occ.StartOffset];
            string surface = paragraph[occ.StartOffset..occ.EndOffset];
            string gloss = options.IncludePhonetic && !string.IsNullOrEmpty(occ.Info.Phonetic)
                ? $"{occ.Info.Phonetic} {occ.Info.BriefMeaning}"
                : occ.Info.BriefMeaning;

            if (options.Format == OutputFormat.Html)
            {
                sb.Append(WebUtility.HtmlEncode(before));
                string tierClass = occ.Info.IsPhrase
                    ? "lm-phrase"
                    : occ.Info.IsOnlineTranslated
                        ? "lm-online"
                        : $"lm-{occ.Info.Level.ToString().ToLowerInvariant()}";
                string titleAttr = WebUtility.HtmlEncode($"{occ.Info.Lemma}: {occ.Info.FullMeaning}");
                sb.Append($"<ruby class=\"lm-word {tierClass}\" title=\"{titleAttr}\">{WebUtility.HtmlEncode(surface)}<rt>{WebUtility.HtmlEncode(gloss)}</rt></ruby>");
            }
            else if (options.Format == OutputFormat.Markdown)
            {
                sb.Append(before);
                sb.Append($"**{surface}** *({gloss})*");
            }
            else
            {
                sb.Append(before);
                sb.Append($"{surface}({gloss})");
            }

            cursor = occ.EndOffset;
        }

        string tail = paragraph[cursor..];
        if (options.Format == OutputFormat.Html)
        {
            sb.Append(WebUtility.HtmlEncode(tail));
            return $"<p>{sb}</p>";
        }

        sb.Append(tail);
        return sb.ToString();
    }

    private static string AppendVocabSummaryIfRequested(
        string body,
        IReadOnlyList<WordOccurrence> glosses,
        AnalyzerOptions options)
    {
        if (!options.IncludeVocabTable || glosses.Count == 0)
            return body;

        var unique = glosses
            .GroupBy(g => g.Info.Lemma, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .ToList();

        var sb = new StringBuilder(body);
        sb.AppendLine();
        sb.AppendLine();

        if (options.Format == OutputFormat.Markdown)
        {
            sb.AppendLine("## 生词表 (Vocabulary List)");
            sb.AppendLine();
            sb.AppendLine("| 词形/原形 | 等级/来源 | 音标 | 释义 |");
            sb.AppendLine("| --- | --- | --- | --- |");
            foreach (var item in unique)
            {
                string tier = item.Info.IsPhrase ? "Phrase" : item.Info.IsOnlineTranslated ? "Online" : item.Info.Level.ToString().ToUpperInvariant();
                string phonetic = item.Info.Phonetic ?? "-";
                sb.AppendLine($"| {item.Info.Lemma} | {tier} | {phonetic} | {item.Info.FullMeaning.Replace("|", "\\|")} |");
            }
        }
        else
        {
            sb.AppendLine("==================== 生词表 ====================");
            foreach (var item in unique)
            {
                string tier = item.Info.IsPhrase ? "PHRASE" : item.Info.IsOnlineTranslated ? "ONLINE" : item.Info.Level.ToString().ToUpperInvariant();
                string phonetic = string.IsNullOrEmpty(item.Info.Phonetic) ? "" : $" {item.Info.Phonetic}";
                sb.AppendLine($"- {item.Info.Lemma} [{tier}]{phonetic}: {item.Info.FullMeaning}");
            }
        }

        return sb.ToString();
    }

    private static string WrapHtmlDocument(
        string bodyHtml,
        IReadOnlyList<WordOccurrence> glosses,
        AnalyzerOptions options)
    {
        var vocabRows = new StringBuilder();
        if (options.IncludeVocabTable && glosses.Count > 0)
        {
            var unique = glosses
                .GroupBy(g => g.Info.Lemma, StringComparer.OrdinalIgnoreCase)
                .Select(g => g.First());

            vocabRows.AppendLine("<section class=\"vocab-list\"><h2>生词表</h2><table><thead><tr><th>词形</th><th>等级/来源</th><th>音标</th><th>释义</th></tr></thead><tbody>");
            foreach (var item in unique)
            {
                string tier = item.Info.IsPhrase ? "Phrase" : item.Info.IsOnlineTranslated ? "Online" : item.Info.Level.ToString().ToUpperInvariant();
                vocabRows.AppendLine($"<tr><td>{WebUtility.HtmlEncode(item.Info.Lemma)}</td><td>{tier}</td><td>{WebUtility.HtmlEncode(item.Info.Phonetic ?? "-")}</td><td>{WebUtility.HtmlEncode(item.Info.FullMeaning)}</td></tr>");
            }
            vocabRows.AppendLine("</tbody></table></section>");
        }

        return $$"""
<!DOCTYPE html>
<html lang="en">
<head>
  <meta charset="UTF-8" />
  <meta name="viewport" content="width=device-width, initial-scale=1.0" />
  <title>LinguaMark Console - 双语生词伴读</title>
  <style>
    body { font-family: -apple-system, BlinkMacSystemFont, "Segoe UI", Roboto, sans-serif; max-width: 820px; margin: 2rem auto; padding: 0 1.25rem; line-height: 2.1; color: #1f2937; background: #fafafa; }
    p { margin-bottom: 1.25rem; }
    ruby.lm-word { background: #fef3c7; padding: 0 2px; border-radius: 3px; cursor: help; }
    ruby.lm-phrase { background: #e0f2fe; }
    ruby.lm-online { background: #dcfce7; }
    rt { font-size: 0.7em; color: #b45309; font-weight: 500; }
    ruby.lm-phrase rt { color: #0369a1; }
    ruby.lm-online rt { color: #15803d; }
    .vocab-list { margin-top: 2.5rem; border-top: 1px solid #e5e7eb; padding-top: 1.5rem; line-height: 1.5; }
    table { width: 100%; border-collapse: collapse; font-size: 0.92rem; }
    th, td { text-align: left; padding: 0.5rem 0.75rem; border-bottom: 1px solid #e5e7eb; }
    th { background: #f3f4f6; }
  </style>
</head>
<body>
  <article>
{{bodyHtml}}
  </article>
  {{vocabRows}}
</body>
</html>
""";
    }

    private static bool IsMostlyLatinText(string text)
    {
        int latin = 0;
        int cjk = 0;
        foreach (char c in text)
        {
            if ((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '\u00C0' && c <= '\u024F'))
                latin++;
            else if ((c >= '\u3040' && c <= '\u30FF') || (c >= '\u3400' && c <= '\u9FFF') ||
                     (c >= '\uAC00' && c <= '\uD7AF') || (c >= '\uF900' && c <= '\uFAFF'))
                cjk++;
        }
        if (latin < 2) return false;
        return (double)cjk / (latin + cjk) < 0.3;
    }
}
