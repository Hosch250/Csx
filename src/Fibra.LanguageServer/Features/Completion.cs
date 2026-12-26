using Fibra.LanguageServer.Features.Emmet;
using Fibra.LanguageServer.Features.Usings;
using Fibra.LanguageServer.Protocol;
using Fibra.LanguageServer.Workspaces;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace Fibra.LanguageServer.Features;

/// <summary>Decides what kind of completion a position needs.</summary>
internal static class Completion
{
    /// <summary>Stands in for a name that isn't typed yet, so that the file parses as it will when it is.</summary>
    private const string Placeholder = "x_";

    /// <summary>What a kind of completion works with.</summary>
    /// <param name="File">With the placeholder in it, if it was needed.</param>
    /// <param name="Name">What's being completed, in the original text. It ends at the caret, or after it within a name.</param>
    public sealed record Request(Snapshot Snapshot, CsxFile File, int Position, Document Document, Protocol.Range Name)
    {
        /// <summary>Completes an item for a type that needs a using directive.</summary>
        public CompletionItem Import(SemanticModel model, int position, INamedTypeSymbol type, CompletionItem item)
        {
            var (text, space) = Imports.Reference(model, position, type);
            return item with
            {
                LabelDetails = new(type.ContainingNamespace.ToDisplayString()),
                Detail = space is null ? text : $"using {space};",
                TextEdit = new(Name, text),
                // What the placeholder changed is after the using directives.
                AdditionalTextEdits = space is null ? null : [UsingDirectives.Add(File.Text, space)],
            };
        }
    }

    /// <param name="trigger">The character that was typed, when that's what asked for completion.</param>
    public static async Task<CompletionList> GetAsync(
        Snapshot snapshot, CsxFile file, int position, char? trigger, CSharpCompletion csharp, CancellationToken cancel)
    {
        var emmet = await EmmetCompletion.GetAsync(snapshot, file, position, cancel);
        var others = trigger is { } typed && EmmetCompletion.IsTrigger(typed) ? [] : await GetNamesAsync(snapshot, file, position, trigger, csharp, cancel);
        // The editor has to ask again as more is typed: an abbreviation expands to something else, and types need a first letter.
        var isIncomplete = emmet is not null || (Rename.NameAt(file.Text, position).IsEmpty && TypeCompletion.TakesTypes(others));
        return new(isIncomplete, emmet is null ? [.. others] : [emmet, .. others]);
    }

    private static async Task<IReadOnlyList<CompletionItem>> GetNamesAsync(
        Snapshot snapshot, CsxFile file, int position, char? trigger, CSharpCompletion csharp, CancellationToken cancel)
    {
        var name = Rename.NameAt(file.Text, position);
        var probe = name.IsEmpty ? WithPlaceholder(snapshot, file, position) : file;
        var request = new Request(snapshot, probe, position, name.IsEmpty ? snapshot.DocumentWith(probe) : snapshot.DocumentOf(file), file.Text.ToRange(name));

        if (probe.Elements.FirstOrDefault(e => e.CloseNameSpan is { } close && close.Start <= position && position <= close.End) is { } closed)
            return [new(closed.Name, CompletionItemKind.Class) { TextEdit = new(file.Text.ToRange(TagNameAt(file.Text, position)), closed.Name) }];
        if (probe.ElementNamedAt(position) is { } element) return await TagCompletion.GetAsync(request, element, cancel);
        if (probe.AttributeNamedAt(position) is var (owner, attribute)) return await AttributeCompletion.GetAsync(request, owner, attribute, cancel);

        // These characters mean something only in markup.
        if (trigger is '<' or '/' or ' ') return [];
        // Without the placeholder where possible: it could be read as part of the code after it.
        if (name.IsEmpty && file.ToCode(position) is not null) request = request with { File = file, Document = snapshot.DocumentOf(file) };
        return await csharp.GetAsync(request, trigger, cancel);
    }

    private static CsxFile WithPlaceholder(Snapshot snapshot, CsxFile file, int position) =>
        file.WithText(file.Text.Replace(position, 0, Placeholder), snapshot.ProjectOf(file).OptionsFor(file.Path));

    /// <summary>With the dots.</summary>
    private static TextSpan TagNameAt(SourceText text, int position)
    {
        var name = Rename.NameAt(text, position);
        while (name.Start > 0 && text[name.Start - 1] == '.') name = TextSpan.FromBounds(Rename.NameAt(text, name.Start - 1).Start, name.End);
        return name;
    }
}
