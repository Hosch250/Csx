using System.Text.Json.Serialization;

namespace GuestbookShared;

/// <param name="Photo">The URL of the photo, or null without one.</param>
public sealed record Message(Guid Id, string Name, string Text, DateTimeOffset SentAt, string? Photo)
{
    /// <summary>The largest photo that the server takes, in bytes.</summary>
    public const int MaxPhotoSize = 2 * 1024 * 1024;
}

/// <summary>The server's answer to a message that it doesn't accept.</summary>
public sealed record Rejection(string Reason);

/// <summary>Reads and writes the JSON without reflection, which a published app doesn't have.</summary>
[JsonSourceGenerationOptions(System.Text.Json.JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(Message[])), JsonSerializable(typeof(Rejection))]
public sealed partial class GuestbookJson : JsonSerializerContext;
