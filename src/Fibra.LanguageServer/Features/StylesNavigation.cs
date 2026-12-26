using Fibra.Compiler.Css;
using Fibra.LanguageServer.Workspaces;
using Microsoft.CodeAnalysis;

namespace Fibra.LanguageServer.Features;

/// <summary>Go to definition from the constants of a .module.css file to the file (spec 5.12).</summary>
internal static class StylesNavigation
{
    /// <summary>The first use of the class name, or the start of the file for the class that has the constants. Null for other symbols.</summary>
    public static async Task<SourceSpan?> FindAsync(Snapshot snapshot, ISymbol symbol, CancellationToken cancel)
    {
        if (symbol.Locations is not [{ SourceTree: { } tree }] || snapshot.Solution.GetDocument(tree) is not SourceGeneratedDocument generated) return null;
        if (!snapshot.Projects.TryGetValue(generated.Project.Id, out var project)) return null;
        var file = generated.Project.AdditionalDocuments.FirstOrDefault(d =>
            d.FilePath is { } path && CssFiles.IsModule(path) && project.Settings.HintName(path) == generated.HintName);
        if (file is null) return null;

        var text = await file.GetTextAsync(cancel);
        if (symbol is INamedTypeSymbol) return new(file.FilePath!, text, default);
        var use = new CssModule(text.ToString()).Classes.FirstOrDefault(c => StylesWriter.ConstantName(c) == symbol.Name);
        return use is null ? null : new(file.FilePath!, text, new(use.Start, use.Length));
    }
}
