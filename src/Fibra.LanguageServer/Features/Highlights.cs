using Fibra.LanguageServer.Workspaces;
using Microsoft.CodeAnalysis.Text;

namespace Fibra.LanguageServer.Features;

/// <summary>Where else in the file the name at the caret is. For an HTML element, its other tag.</summary>
internal static class Highlights
{
    public static async Task<IReadOnlyList<TextSpan>> GetAsync(Snapshot snapshot, CsxFile file, int position, CancellationToken cancel)
    {
        if (file.ElementNamedAt(position) is { IsIntrinsic: true } element) return [.. Rename.TagNames(element)];
        if (await SymbolFinding.FindAsync(snapshot, file, position, cancel) is not { } symbol) return [];
        var names = (await SymbolFinding.DeclarationsAsync(snapshot, symbol, cancel))
            .Concat(await SymbolFinding.ReferencesAsync(snapshot, symbol, cancel))
            .Where(name => Snapshot.PathComparer.Equals(name.Path, file.Path)).ToList();
        return [.. names.Concat(names.SelectMany(name => Rename.CloseTagOf(snapshot, name))).Select(name => name.Span).Distinct()];
    }
}
