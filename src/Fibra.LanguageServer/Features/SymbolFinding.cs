using Fibra.LanguageServer.Packages;
using Fibra.LanguageServer.Protocol;
using Fibra.LanguageServer.Workspaces;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.FindSymbols;
using Microsoft.CodeAnalysis.Text;
using Location = Microsoft.CodeAnalysis.Location;

namespace Fibra.LanguageServer.Features;

/// <summary>A name in a .csxm or .cs file.</summary>
internal sealed record SourceSpan(string Path, SourceText Text, TextSpan Span)
{
    public string Name => Text.ToString(Span).TrimStart('@');
    public Protocol.Location ToLocation() => new(Conversions.ToUri(Path), Text.ToRange(Span));
}

/// <summary>Finds what's at a position, where it's declared, and where it's used.</summary>
internal static class SymbolFinding
{
    /// <summary>For a close tag, what its open tag stands for.</summary>
    public static async Task<ISymbol?> FindAsync(Snapshot snapshot, CsxFile file, int position, CancellationToken cancel)
    {
        if (file.ElementNamedAt(position) is { } element)
        {
            // In "Ui.Button", the caret may be on "Ui".
            var name = element.CloseNameSpan is { } close && close.Start <= position && position <= close.End ? close : element.NameSpan;
            position = Math.Min(element.NameSpan.Start + position - name.Start, element.NameSpan.End);
        }
        if (file.ToCode(position) is not { } inCode) return null;
        var document = snapshot.DocumentOf(file);
        var symbol = await SymbolFinder.FindSymbolAtPositionAsync(document, inCode, cancel);
        // The end of "x" in "{x}" is where the ")" of the generated call is.
        if (symbol is null && file.ToCode(position - 1) is { } before) symbol = await SymbolFinder.FindSymbolAtPositionAsync(document, before, cancel);
        return symbol is IAliasSymbol alias ? alias.Target : symbol;
    }

    /// <summary>Where the symbol is declared in files that the user can edit or read.</summary>
    public static async Task<List<SourceSpan>> DeclarationsAsync(Snapshot snapshot, ISymbol symbol, CancellationToken cancel)
    {
        var symbols = await RelatedSymbols.ExpandAsync(snapshot, symbol, cancel);
        return [.. symbols.SelectMany(s => s.Locations).Select(l => ToSource(snapshot, l)).OfType<SourceSpan>().Distinct()];
    }

    /// <summary>Like its declarations, but also opens the CSS file of a constant, and the source of a package.</summary>
    public static async Task<List<SourceSpan>> DefinitionsAsync(Snapshot snapshot, ISymbol symbol, CancellationToken cancel)
    {
        var declarations = await DeclarationsAsync(snapshot, symbol, cancel);
        if (declarations.Count > 0) return declarations;
        if (await StylesNavigation.FindAsync(snapshot, symbol, cancel) is { } inCss) return [inCss];
        return await PackageNavigation.FindAsync(snapshot, symbol, cancel) is { } inPackage ? [inPackage] : [];
    }

    public static async Task<List<SourceSpan>> ReferencesAsync(Snapshot snapshot, ISymbol symbol, CancellationToken cancel)
    {
        var found = new List<SourceSpan>();
        foreach (var related in await RelatedSymbols.ExpandAsync(snapshot, symbol, cancel))
            foreach (var referenced in await SymbolFinder.FindReferencesAsync(related, snapshot.Solution, cancel))
                found.AddRange(referenced.Locations.Where(l => !l.IsImplicit).Select(l => ToSource(snapshot, l.Location)).OfType<SourceSpan>());
        return [.. found.Distinct()];
    }

    /// <summary>Null for a location in generated code that no source text corresponds to.</summary>
    private static SourceSpan? ToSource(Snapshot snapshot, Location location)
    {
        if (location.SourceTree is not { } tree || snapshot.Solution.GetDocument(tree) is not { } document) return null;
        if (snapshot.FileOf(document.Id) is { } file)
            return file.Code.ToCopiedSource(location.SourceSpan) is { } span ? new(file.Path, file.Text, span) : null;
        return document is SourceGeneratedDocument || !File.Exists(document.FilePath) ? null : new(document.FilePath, tree.GetText(), location.SourceSpan);
    }
}
