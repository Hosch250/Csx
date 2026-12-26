using Fibra.Compiler;
using Fibra.LanguageServer.Protocol;
using Fibra.LanguageServer.Workspaces;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;

namespace Fibra.LanguageServer.Features;

/// <summary>Renames in every file. Both tags of an element change together.</summary>
internal static class Rename
{
    /// <summary>What the editor shows to be renamed, or null when that isn't possible here.</summary>
    public static async Task<PrepareRename?> PrepareAsync(Snapshot snapshot, CsxFile file, int position, CancellationToken cancel)
    {
        var name = NameAt(file.Text, position);
        if (name.IsEmpty) return null;
        if (IntrinsicAt(file, position) is null)
        {
            var symbol = await SymbolFinding.FindAsync(snapshot, file, position, cancel);
            if (symbol is null || (await SymbolFinding.DeclarationsAsync(snapshot, symbol, cancel)).Count == 0) return null;
        }
        return new(file.Text.ToRange(name), file.Text.ToString(name));
    }

    /// <exception cref="ArgumentException">The new name can't be used. The message is for the user.</exception>
    public static async Task<WorkspaceEdit?> GetEditAsync(Snapshot snapshot, CsxFile file, int position, string newName, CancellationToken cancel)
    {
        if (IntrinsicAt(file, position) is { } element) return ToEdit(TagNames(element).Select(span => new SourceSpan(file.Path, file.Text, span)), _ => newName);

        if (await SymbolFinding.FindAsync(snapshot, file, position, cancel) is not { } symbol) return null;
        if (!SyntaxFacts.IsValidIdentifier(newName)) throw new ArgumentException($"'{newName}' isn't a valid name.");
        var isComponent = symbol is INamedTypeSymbol type && RelatedSymbols.IsComponent(type);
        if (isComponent && char.IsLower(newName[0])) throw new ArgumentException("The name of a component must start with an uppercase letter.");

        var declarations = await SymbolFinding.DeclarationsAsync(snapshot, symbol, cancel);
        if (declarations.Count == 0) throw new ArgumentException($"'{symbol.Name}' is declared outside this workspace.");
        var spans = declarations.Concat(await SymbolFinding.ReferencesAsync(snapshot, symbol, cancel)).ToList();
        spans.AddRange([.. spans.SelectMany(span => CloseTagOf(snapshot, span))]);
        // The name may be written in another way, such as "Memo" for "MemoAttribute".
        return ToEdit(spans.Where(span => span.Name == symbol.Name).Distinct(), span => IsAttributeName(snapshot, span) ? newName : Escape(newName));
    }

    /// <summary>The spans of an element's name in its tags.</summary>
    public static IEnumerable<TextSpan> TagNames(MarkupElement element) =>
        element.CloseNameSpan is { } close ? [element.NameSpan, close] : [element.NameSpan];

    /// <summary>The same part of the name in the close tag, if the span is in an open tag's.</summary>
    public static IEnumerable<SourceSpan> CloseTagOf(Snapshot snapshot, SourceSpan name)
    {
        if (!snapshot.Files.TryGetValue(name.Path, out var file)) yield break;
        foreach (var element in file.Elements)
            if (element.NameSpan.Contains(name.Span) && element.CloseNameSpan is { } close && close.Length == element.NameSpan.Length)
                yield return name with { Span = new(close.Start + name.Span.Start - element.NameSpan.Start, name.Span.Length) };
    }

    private static MarkupElement? IntrinsicAt(CsxFile file, int position) =>
        file.ElementNamedAt(position) is { IsIntrinsic: true } element ? element : null;

    /// <summary>In markup, a keyword is written without "@" (spec 3.3).</summary>
    private static bool IsAttributeName(Snapshot snapshot, SourceSpan span) =>
        snapshot.Files.TryGetValue(span.Path, out var file) && file.AttributeNamedAt(span.Span.Start)?.Attribute.NameSpan == span.Span;

    private static string Escape(string name) => SyntaxFacts.GetKeywordKind(name) == SyntaxKind.None ? name : "@" + name;

    private static WorkspaceEdit ToEdit(IEnumerable<SourceSpan> spans, Func<SourceSpan, string> newName) => new(spans
        .GroupBy(span => Conversions.ToUri(span.Path))
        .ToDictionary(group => group.Key, group => group.Select(span => new TextEdit(span.Text.ToRange(span.Span), newName(span))).ToList()));

    public static TextSpan NameAt(SourceText text, int position)
    {
        var (start, end) = (position, position);
        while (start > 0 && SyntaxFacts.IsIdentifierPartCharacter(text[start - 1])) start--;
        while (end < text.Length && SyntaxFacts.IsIdentifierPartCharacter(text[end])) end++;
        return TextSpan.FromBounds(start, end);
    }
}
