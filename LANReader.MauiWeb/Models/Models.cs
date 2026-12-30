using System.Text.Json.Serialization;

namespace LANReader.MauiWeb.Models;

public sealed class BookInfo
{
    [JsonPropertyName("id")]
    public int Id { get; set; }

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("lastReadTime")]
    public string LastReadTime { get; set; } = string.Empty;

    [JsonPropertyName("description")]
    public string? Description { get; set; }

    [JsonIgnore]
    public bool HasDescription => !string.IsNullOrWhiteSpace(Description);

    [JsonIgnore]
    public string DescriptionDisplay => HasDescription ? $"注：{Description}" : string.Empty;

    [JsonIgnore]
    public string LastReadTimeDisplay => $"最后阅读：{LastReadTime}";
}

public sealed class OutlineItem
{
    [JsonPropertyName("page")]
    public int Page { get; set; }

    [JsonPropertyName("title")]
    public string Title { get; set; } = string.Empty;
}

public sealed class CommentItem
{
    [JsonPropertyName("page")]
    public int Page { get; set; }

    [JsonPropertyName("id")]
    public int Id { get; set; }

    [JsonPropertyName("comment")]
    public string Comment { get; set; } = string.Empty;
}

public sealed class AddBookRequest
{
    [JsonPropertyName("filePath")]
    public string FilePath { get; set; } = string.Empty;
}

public sealed class AddCommentRequest
{
    [JsonPropertyName("comment")]
    public string Comment { get; set; } = string.Empty;
}

public sealed class EnabledDarkRequest
{
    [JsonPropertyName("enabledDark")]
    public bool EnabledDark { get; set; }
}

[JsonSerializable(typeof(List<BookInfo>))]
[JsonSerializable(typeof(BookInfo))]
[JsonSerializable(typeof(List<OutlineItem>))]
[JsonSerializable(typeof(List<CommentItem>))]
[JsonSerializable(typeof(AddBookRequest))]
[JsonSerializable(typeof(AddCommentRequest))]
[JsonSerializable(typeof(EnabledDarkRequest))]
[JsonSerializable(typeof(bool))]
public sealed partial class AppJsonContext : JsonSerializerContext
{
}
