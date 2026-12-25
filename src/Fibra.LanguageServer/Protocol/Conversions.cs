using Microsoft.CodeAnalysis.Text;

namespace Fibra.LanguageServer.Protocol;

/// <summary>Between the protocol's positions and URIs and Roslyn's.</summary>
internal static class Conversions
{
    public static Range ToRange(this SourceText text, TextSpan span)
    {
        var lines = text.Lines.GetLinePositionSpan(span);
        return new(new(lines.Start.Line, lines.Start.Character), new(lines.End.Line, lines.End.Character));
    }

    /// <summary>A position past the end of a line or of the file counts as that end.</summary>
    public static int ToOffset(this SourceText text, Position position)
    {
        if (position.Line >= text.Lines.Count) return text.Length;
        var line = text.Lines[position.Line];
        return Math.Min(line.Start + position.Character, line.End);
    }

    public static TextSpan ToSpan(this SourceText text, Range range) =>
        TextSpan.FromBounds(text.ToOffset(range.Start), text.ToOffset(range.End));

    /// <summary>VS Code writes "file:///c%3A/x", which Uri reads as a path on this computer.</summary>
    public static string ToPath(string uri) => Path.GetFullPath(new Uri(Uri.UnescapeDataString(uri).Replace("#", "%23")).LocalPath);

    public static string ToUri(string path) => new Uri(path).AbsoluteUri;
}
