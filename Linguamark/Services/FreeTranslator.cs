using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;

namespace Linguamark.Services;

/// <summary>
/// Free online translator using Google Translate's public GTX endpoint
/// (same mechanism as LinguaMark's src/background/free-translate.ts, no AI API key required).
/// Includes concurrency limiting, retry, local JSON caching, and CJK validation.
/// </summary>
public sealed class FreeTranslator
{
    private static readonly HttpClient SharedHttpClient = new()
    {
        Timeout = TimeSpan.FromSeconds(10)
    };

    private readonly string _baseUrl;
    private readonly string _targetLang;
    private readonly bool _useCache;
    private readonly string _cachePath;
    private readonly SemaphoreSlim _limiter = new(4, 4);
    private readonly ConcurrentDictionary<string, string> _cache = new(StringComparer.OrdinalIgnoreCase);
    private bool _cacheDirty;

    public bool NetworkUnavailable { get; private set; }
    public string? LastError { get; private set; }

    public FreeTranslator(string baseUrl = "https://translate.googleapis.com", string targetLang = "zh-CN", bool useCache = true, string? cachePath = null)
    {
        _baseUrl = string.IsNullOrWhiteSpace(baseUrl)
            ? "https://translate.googleapis.com"
            : baseUrl.Trim().TrimEnd('/');
        _targetLang = string.IsNullOrWhiteSpace(targetLang) ? "zh-CN" : targetLang.Trim();
        _useCache = useCache;
        _cachePath = cachePath ?? Path.Combine(AppContext.BaseDirectory, "translation_cache.json");

        if (_useCache)
            LoadCache();
    }

    private string CacheKey(string word) => $"{_targetLang}:{word.Trim().ToLowerInvariant()}";

    private void LoadCache()
    {
        try
        {
            if (!File.Exists(_cachePath))
                return;
            string json = File.ReadAllText(_cachePath, Encoding.UTF8);
            var loaded = JsonSerializer.Deserialize<Dictionary<string, string>>(json);
            if (loaded == null)
                return;
            foreach (var kv in loaded)
                _cache[kv.Key] = kv.Value;
        }
        catch
        {
            // Ignore corrupt cache files and start fresh.
        }
    }

    public void SaveCache()
    {
        if (!_useCache || !_cacheDirty)
            return;
        try
        {
            var dict = new Dictionary<string, string>(_cache, StringComparer.OrdinalIgnoreCase);
            string json = JsonSerializer.Serialize(dict, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(_cachePath, json, Encoding.UTF8);
            _cacheDirty = false;
        }
        catch
        {
            // Cache persistence is best-effort only.
        }
    }

    public async Task<Dictionary<string, string>> TranslateBatchAsync(IEnumerable<string> words)
    {
        var results = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var unique = words
            .Select(w => w.Trim().ToLowerInvariant())
            .Where(w => w.Length >= 3)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (unique.Count == 0)
            return results;

        var tasks = unique.Select(async word =>
        {
            string? zh = await TranslateSingleAsync(word);
            return (word, zh);
        });

        var completed = await Task.WhenAll(tasks);
        foreach (var (word, zh) in completed)
        {
            if (!string.IsNullOrWhiteSpace(zh))
                results[word] = zh;
        }

        SaveCache();
        return results;
    }

    public async Task<string?> TranslateSingleAsync(string word)
    {
        string clean = word.Trim().ToLowerInvariant();
        if (clean.Length < 3)
            return null;

        string key = CacheKey(clean);
        if (_useCache && _cache.TryGetValue(key, out var cached))
            return string.IsNullOrWhiteSpace(cached) ? null : cached;

        if (NetworkUnavailable)
            return null;

        string url = $"{_baseUrl}/translate_a/single?client=gtx&sl=auto&tl={Uri.EscapeDataString(_targetLang)}&dt=t";

        await _limiter.WaitAsync();
        try
        {
            if (NetworkUnavailable)
                return null;

            for (int attempt = 0; attempt < 2; attempt++)
            {
                try
                {
                    using var content = new StringContent(
                        $"q={Uri.EscapeDataString(clean)}",
                        Encoding.UTF8,
                        "application/x-www-form-urlencoded");

                    using var response = await SharedHttpClient.PostAsync(url, content);
                    if (!response.IsSuccessStatusCode)
                    {
                        LastError = $"免费翻译请求失败 ({(int)response.StatusCode})";
                        if (attempt == 0)
                        {
                            await Task.Delay(350);
                            continue;
                        }
                        return null;
                    }

                    string body = await response.Content.ReadAsStringAsync();
                    string translated = ParseGtxSingleResponse(body);

                    // Skip untranslated echoes (e.g., proper nouns / unknown brand names returned verbatim)
                    if (string.IsNullOrWhiteSpace(translated) ||
                        string.Equals(translated, clean, StringComparison.OrdinalIgnoreCase) ||
                        !ContainsChinese(translated))
                    {
                        return null;
                    }

                    if (_useCache)
                    {
                        _cache[key] = translated;
                        _cacheDirty = true;
                    }
                    return translated;
                }
                catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
                {
                    LastError = ex.Message;
                    if (attempt == 0)
                    {
                        await Task.Delay(350);
                    }
                    else
                    {
                        NetworkUnavailable = true;
                    }
                }
            }
        }
        finally
        {
            _limiter.Release();
        }

        return null;
    }

    public static string ParseGtxSingleResponse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Array || root.GetArrayLength() == 0)
            return "";

        var segments = root[0];
        if (segments.ValueKind != JsonValueKind.Array)
            return "";

        var sb = new StringBuilder();
        foreach (var seg in segments.EnumerateArray())
        {
            if (seg.ValueKind == JsonValueKind.Array && seg.GetArrayLength() > 0 && seg[0].ValueKind == JsonValueKind.String)
                sb.Append(seg[0].GetString());
        }
        return sb.ToString().Trim();
    }

    private static bool ContainsChinese(string text)
    {
        foreach (char c in text)
        {
            if (c >= '\u4E00' && c <= '\u9FFF')
                return true;
        }
        return false;
    }
}
