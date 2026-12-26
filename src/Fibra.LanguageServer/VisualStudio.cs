using System.Text.Json.Serialization;
using Fibra.LanguageServer.Features;
using Fibra.LanguageServer.Formatting;
using Fibra.LanguageServer.Protocol;
using Fibra.LanguageServer.Workspaces;

namespace Fibra.LanguageServer;

/// <summary>What Visual Studio does in its own way. Other editors get this from their extension.</summary>
internal static class VisualStudio
{
    /// <summary>For the server's capabilities: ask for text to insert after a "&gt;".</summary>
    public static readonly AutoInsertOptions AutoInsert = new([">"]);

    /// <summary>The close tag, as a snippet that leaves the caret in front of it.</summary>
    public static AutoInsertion? CloseTagAt(CsxFile file, Position position) =>
        TagEditing.CloseTagFor(file, file.Text.ToOffset(position)) is { } tag
            ? new(InsertTextFormat.Snippet, new(new(position, position), "$0" + tag)) : null;

    /// <summary>Tabs in a snippet mean one level. Visual Studio inserts them as they are, also in a file with spaces.</summary>
    public static CompletionList? Indented(CompletionList? list, CsxFile file)
    {
        if (list is null || FileIndentation.SizeOf(file.Text.Lines.Select(line => line.ToString())) is not { } size) return list;
        return list with { Items = [.. list.Items.Select(item => Indented(item, new(' ', size)))] };
    }

    private static CompletionItem Indented(CompletionItem item, string level) =>
        item is { InsertTextFormat: InsertTextFormat.Snippet, TextEdit: { } edit } ? item with { TextEdit = edit with { NewText = edit.NewText.Replace("\t", level) } } : item;
}

internal sealed record AutoInsertOptions([property: JsonPropertyName("_vs_triggerCharacters")] string[] TriggerCharacters);

internal sealed record AutoInsertParams(
    [property: JsonPropertyName("_vs_textDocument")] DocumentId TextDocument,
    [property: JsonPropertyName("_vs_position")] Position Position);

internal sealed record AutoInsertion(
    [property: JsonPropertyName("_vs_textEditFormat")] InsertTextFormat Format,
    [property: JsonPropertyName("_vs_textEdit")] TextEdit Edit);
