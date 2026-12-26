using Fibra.Compiler;
using Fibra.LanguageServer.Protocol;
using Fibra.LanguageServer.Workspaces;

namespace Fibra.LanguageServer.Features;

/// <summary>Keeps open and close tags together while typing.</summary>
internal static class TagEditing
{
    /// <summary>The close tag to insert after a "&gt;" that was just typed, or null.</summary>
    public static string? CloseTagFor(CsxFile file, int position)
    {
        if (position < 2 || file.Text[position - 1] != '>') return null;
        var elements = file.Elements.ToList();
        if (elements.LastOrDefault(e => e.OpenTagEnd == position && file.Text[position - 2] != '/') is not { } typed) return null;

        // Between <div> and </div>, the new <div> takes the close tag, and the one around it is what lacks one.
        var lacksCloseTag = elements.Any(e => e.Name == typed.Name && e.CloseNameSpan is null && HasOpenTagOnly(file, e) && e.Span.Contains(typed.Span));
        return lacksCloseTag ? $"</{typed.Name}>" : null;
    }

    private static bool HasOpenTagOnly(CsxFile file, MarkupElement element) =>
        file.Text[element.OpenTagEnd - 1] == '>' && file.Text[element.OpenTagEnd - 2] != '/';

    /// <summary>The names in both tags, which the editor then changes together.</summary>
    public static LinkedEditingRanges? LinkedNames(CsxFile file, int position) =>
        file.ElementNamedAt(position) is { CloseNameSpan: { } close } element && close.Length == element.NameSpan.Length
            ? new([file.Text.ToRange(element.NameSpan), file.Text.ToRange(close)]) : null;
}
