using System.Security.Cryptography;
using System.Text;
using Microsoft.CodeAnalysis.Text;

namespace Fibra.LanguageServer.Packages;

/// <summary>Gets the source files that a PDB describes, as files that the editor can open.</summary>
internal static class SourceFiles
{
    private static readonly Guid Sha1 = new("FF1816EC-AA5E-4D10-87F7-6F4963833460");
    private static readonly Guid Sha256 = new("8829D00F-11B8-4213-878B-770E8597AC16");
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10), MaxResponseContentBufferSize = 10_000_000 };

    /// <summary>For code that isn't the user's. Outside every project, and read-only.</summary>
    private static readonly string Folder = Path.Combine(Path.GetTempPath(), "fibra-sources");

    /// <summary>Null when the content isn't available, or isn't what the package was built from.</summary>
    public static async Task<(string Path, SourceText Text)?> OpenAsync(SourceDocument document, CancellationToken cancel)
    {
        var copy = CopyPath(Convert.ToHexString(document.Hash), DebugInfo.FileName(document.Path));
        // On the computer that built the package, the file itself may still be there.
        foreach (var path in new[] { document.Path, copy })
            if (Path.IsPathFullyQualified(path) && File.Exists(path) && Matching(document, await File.ReadAllBytesAsync(path, cancel)) is { } there)
                return (path, Decode(there));

        var content = document.Embedded ?? (document.Url is { } url ? await DownloadAsync(url, cancel) : null);
        if (content is null || Matching(document, content) is not { } original) return null;
        Write(copy, original);
        return (copy, Decode(original));
    }

    private static SourceText Decode(byte[] content) => SourceText.From(new MemoryStream(content), Encoding.UTF8);

    private static async Task<byte[]?> DownloadAsync(string url, CancellationToken cancel)
    {
        if (!url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return null;
        try
        {
            return await Http.GetByteArrayAsync(url, cancel);
        }
        catch (HttpRequestException) { return null; }
        // Too slow. A cancelled request is the caller's business.
        catch (TaskCanceledException) when (!cancel.IsCancellationRequested) { return null; }
    }

    /// <summary>
    /// The content if its hash is right. Git may have changed the line breaks on the computer that built the package, so
    /// it's also tried with the other kind.
    /// </summary>
    internal static byte[]? Matching(SourceDocument document, byte[] content)
    {
        if (IsMatch(document, content)) return content;
        var unix = Encoding.Latin1.GetString(content).Replace("\r\n", "\n");
        return new[] { unix, unix.Replace("\n", "\r\n") }.Select(Encoding.Latin1.GetBytes).FirstOrDefault(c => IsMatch(document, c));
    }

    private static bool IsMatch(SourceDocument document, byte[] content) =>
        (document.HashAlgorithm == Sha256 && SHA256.HashData(content).AsSpan().SequenceEqual(document.Hash))
        || (document.HashAlgorithm == Sha1 && SHA1.HashData(content).AsSpan().SequenceEqual(document.Hash));

    /// <param name="key">Files with the same name and different content need different ones.</param>
    public static string CopyPath(string key, string fileName) => Path.Combine(Folder, key[..Math.Min(16, key.Length)], fileName);

    public static void Write(string path, byte[] content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        if (File.Exists(path)) File.SetAttributes(path, FileAttributes.Normal);
        File.WriteAllBytes(path, content);
        File.SetAttributes(path, FileAttributes.ReadOnly);
    }
}
