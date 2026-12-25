using System.Collections.Concurrent;

namespace GuestbookServer;

public sealed record Photo(byte[] Content, string Type);

/// <summary>The uploaded photos, by the id of their message. In memory, like the messages.</summary>
public sealed class Photos
{
    private readonly ConcurrentDictionary<Guid, Photo> _photos = [];

    public Photo? Find(Guid id) => _photos.GetValueOrDefault(id);
    public void Add(Guid id, Photo photo) => _photos[id] = photo;

    /// <summary>Null when it isn't an image of a type that is safe to show.</summary>
    public static async Task<Photo?> ReadAsync(IFormFile file, CancellationToken cancel)
    {
        using var content = new MemoryStream();
        await file.CopyToAsync(content, cancel);
        var bytes = content.ToArray();
        return TypeOf(bytes) is { } type ? new(bytes, type) : null;
    }

    /// <summary>From how the file starts, because its name and its declared type can say anything.</summary>
    private static string? TypeOf(ReadOnlySpan<byte> file)
    {
        if (file is [0x89, (byte)'P', (byte)'N', (byte)'G', ..]) return "image/png";
        if (file is [0xFF, 0xD8, 0xFF, ..]) return "image/jpeg";
        if (file.StartsWith("GIF8"u8)) return "image/gif";
        return file.StartsWith("RIFF"u8) && file.Length > 12 && file[8..12].SequenceEqual("WEBP"u8) ? "image/webp" : null;
    }
}
