using System.Net.Http.Json;
using LANReader.MauiWeb.Models;

namespace LANReader.MauiWeb.Services;

public sealed class ReaderApiClient
{
    private readonly HttpClient _httpClient;

    public ReaderApiClient(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public async Task<string> GetServerIpAsync(CancellationToken ct = default)
    {
        return (await _httpClient.GetStringAsync("api/server-ip", ct)).Trim();
    }

    public async Task<List<BookInfo>> GetBooksAsync(CancellationToken ct = default)
    {
        var result = await _httpClient.GetFromJsonAsync(
            "api/books",
            AppJsonContext.Default.ListBookInfo,
            ct);
        return result ?? [];
    }

    public async Task<(bool Ok, string ErrorMessage)> AddBookAsync(string filePath, CancellationToken ct = default)
    {
        var response = await _httpClient.PostAsJsonAsync(
            "api/books/add",
            new AddBookRequest { FilePath = filePath },
            AppJsonContext.Default.AddBookRequest,
            ct);

        if (response.IsSuccessStatusCode)
        {
            return (true, string.Empty);
        }

        var msg = await response.Content.ReadAsStringAsync(ct);
        return (false, msg);
    }

    public async Task<string> GetBookNameAsync(int bookId, CancellationToken ct = default)
    {
        return (await _httpClient.GetStringAsync($"api/book/{bookId}", ct)).Trim('"');
    }

    public async Task<int> GetPageCountAsync(int bookId, CancellationToken ct = default)
    {
        var text = await _httpClient.GetStringAsync($"api/book/{bookId}/count", ct);
        return int.TryParse(text.Trim(), out var count) && count > 0 ? count : 1;
    }

    public async Task<int> GetLastPageAsync(int bookId, CancellationToken ct = default)
    {
        var text = await _httpClient.GetStringAsync($"api/book/{bookId}/last", ct);
        return int.TryParse(text.Trim(), out var page) && page > 0 ? page : 1;
    }

    public string GetPageImageUrl(int bookId, int pageNumber, long cacheKey)
    {
        var baseUri = _httpClient.BaseAddress ?? new Uri("http://localhost:5000/");
        return new Uri(baseUri, $"api/book/{bookId}/page/{pageNumber}?t={cacheKey}").ToString();
    }

    public async Task<List<OutlineItem>> GetOutlinesAsync(int bookId, CancellationToken ct = default)
    {
        var result = await _httpClient.GetFromJsonAsync(
            $"api/book/{bookId}/outlines",
            AppJsonContext.Default.ListOutlineItem,
            ct);
        return result ?? [];
    }

    public async Task<List<CommentItem>> GetCommentsAsync(
        int bookId,
        int pageNumber,
        int mode = 0,
        int top = 0,
        int bottom = 0,
        CancellationToken ct = default)
    {
        var url = $"api/book/{bookId}/page/{pageNumber}/comments?mode={mode}&top={top}&bottom={bottom}";
        var result = await _httpClient.GetFromJsonAsync(
            url,
            AppJsonContext.Default.ListCommentItem,
            ct);
        return result ?? [];
    }

    public async Task<bool> HasMoreBeforeAsync(int bookId, int pageNumber, CancellationToken ct = default)
    {
        return await _httpClient.GetFromJsonAsync(
            $"api/book/{bookId}/page/{pageNumber}/comments/hasMoreBefore",
            AppJsonContext.Default.Boolean,
            ct);
    }

    public async Task<bool> HasMoreAfterAsync(int bookId, int pageNumber, CancellationToken ct = default)
    {
        return await _httpClient.GetFromJsonAsync(
            $"api/book/{bookId}/page/{pageNumber}/comments/hasMoreAfter",
            AppJsonContext.Default.Boolean,
            ct);
    }

    public async Task<(bool Ok, string ErrorMessage)> AddCommentAsync(
        int bookId,
        int pageNumber,
        int commentId,
        string comment,
        CancellationToken ct = default)
    {
        var response = await _httpClient.PostAsJsonAsync(
            $"api/book/{bookId}/page/{pageNumber}/addComment/{commentId}",
            new AddCommentRequest { Comment = comment },
            AppJsonContext.Default.AddCommentRequest,
            ct);

        if (response.IsSuccessStatusCode)
        {
            return (true, string.Empty);
        }

        var msg = await response.Content.ReadAsStringAsync(ct);
        return (false, msg);
    }

    public async Task<bool> GetEnabledDarkAsync(int bookId, int pageNumber, CancellationToken ct = default)
    {
        var text = await _httpClient.GetStringAsync($"api/book/{bookId}/page/{pageNumber}/enabledDark", ct);
        return int.TryParse(text.Trim(), out var value) && value == 1;
    }

    public async Task<(bool Ok, string ErrorMessage)> UpdateDarkModeAsync(
        int bookId,
        int pageNumber,
        bool enabledDark,
        CancellationToken ct = default)
    {
        var response = await _httpClient.PostAsJsonAsync(
            $"api/book/{bookId}/page/{pageNumber}/enabledDark",
            new EnabledDarkRequest { EnabledDark = enabledDark },
            AppJsonContext.Default.EnabledDarkRequest,
            ct);

        if (response.IsSuccessStatusCode)
        {
            return (true, string.Empty);
        }

        var msg = await response.Content.ReadAsStringAsync(ct);
        return (false, msg);
    }

    public async Task<string> GetPageTextAsync(int bookId, int pageNumber, CancellationToken ct = default)
    {
        return await _httpClient.GetStringAsync($"api/book/{bookId}/page/{pageNumber}/text", ct);
    }
}
