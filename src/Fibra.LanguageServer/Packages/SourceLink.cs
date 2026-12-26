using System.Text.Json;

namespace Fibra.LanguageServer.Packages;

/// <summary>Source Link maps paths to URLs, in JSON: { "documents": { "C:\\repo\\*": "https://example.com/commit/*" } }.</summary>
internal static class SourceLink
{
    /// <summary>Null when the file isn't in a repository that the map knows.</summary>
    public static string? FindUrl(byte[] sourceLink, string path)
    {
        using var json = JsonDocument.Parse(sourceLink);
        if (!json.RootElement.TryGetProperty("documents", out var documents)) return null;
        // The longest pattern is the one for the innermost repository.
        foreach (var entry in documents.EnumerateObject().OrderByDescending(d => d.Name.Length))
        {
            var url = entry.Value.GetString()!;
            if (!entry.Name.EndsWith('*'))
            {
                if (entry.Name.Equals(path, StringComparison.OrdinalIgnoreCase)) return url;
            }
            else if (path.StartsWith(entry.Name[..^1], StringComparison.OrdinalIgnoreCase))
                return url.Replace("*", string.Join('/', path[(entry.Name.Length - 1)..].Split('/', '\\').Select(Uri.EscapeDataString)));
        }
        return null;
    }
}
