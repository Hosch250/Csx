using Fibra.LanguageServer.Features;
using Fibra.LanguageServer.Workspaces;
using Microsoft.CodeAnalysis;

namespace Fibra.LanguageServer.Packages;

/// <summary>
/// Go to definition for what comes from a package (spec 8). It opens the original source if the package's debug
/// information leads to it, and decompiled code otherwise.
/// </summary>
internal static class PackageNavigation
{
    /// <summary>Null when the symbol isn't from a package, or no code for it can be had.</summary>
    public static async Task<SourceSpan?> FindAsync(Snapshot snapshot, ISymbol symbol, CancellationToken cancel)
    {
        if (await PackageSymbol.FindAsync(snapshot, symbol, cancel) is not { } target) return null;
        return await FindOriginalAsync(target, cancel) ?? await Task.Run(() => FindDecompiled(target, cancel), cancel);
    }

    private static async Task<SourceSpan?> FindOriginalAsync(PackageSymbol target, CancellationToken cancel)
    {
        using var debugInfo = DebugInfo.Open(target.AssemblyPath);
        if (debugInfo is null) return null;
        SourceSpan? type = null;
        foreach (var document in debugInfo.DocumentsOf(target.TypeName))
        {
            if (await SourceFiles.OpenAsync(document, cancel) is not var (path, text)) continue;
            if (target.FindIn(document.Path, text) is { } span) return new(path, text, span);
            // Generated members, such as a component's Create, aren't in the source, but their type is.
            if (target.OfType.FindIn(document.Path, text) is { } typeSpan) type ??= new(path, text, typeSpan);
        }
        return type;
    }

    private static SourceSpan? FindDecompiled(PackageSymbol target, CancellationToken cancel)
    {
        if (Decompilation.Open(target.AssemblyPath, target.TypeName, cancel) is not var (path, text)) return null;
        return (target.FindIn(path, text) ?? target.OfType.FindIn(path, text)) is { } span ? new(path, text, span) : null;
    }
}
