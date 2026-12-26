using System.Text;
using Microsoft.CodeAnalysis;

namespace Fibra.LanguageServer.Features;

/// <summary>Writes Roslyn's descriptions as Markdown.</summary>
internal static class Markdown
{
    public static string Code(string csharp) => $"```csharp\n{csharp}\n```";

    /// <summary>The first line is a declaration, and what follows is text.</summary>
    public static string From(IEnumerable<TaggedText> parts)
    {
        var all = parts.ToList();
        var end = all.FindIndex(part => part.Tag == TextTags.LineBreak);
        if (end < 0) return Code(Join(all));
        var rest = Join(all.Skip(end + 1)).Trim();
        return rest == "" ? Code(Join(all.Take(end))) : $"{Code(Join(all.Take(end)))}\n\n{Escape(rest)}";
    }

    public static string Join(IEnumerable<TaggedText> parts) => string.Concat(parts.Select(part => part.Text));

    public static string Escape(string text)
    {
        var output = new StringBuilder();
        foreach (var c in text.ReplaceLineEndings("\n"))
        {
            if (c is '\\' or '`' or '*' or '_' or '{' or '}' or '[' or ']' or '<' or '>' or '#' or '|') output.Append('\\');
            // A single line break would join the lines.
            output.Append(c == '\n' ? "  \n" : c);
        }
        return output.ToString();
    }
}
