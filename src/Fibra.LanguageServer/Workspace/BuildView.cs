using Fibra.Compiler;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace Fibra.LanguageServer;

/// <summary>
/// A file as a build lowers it. The documents in a <see cref="Snapshot"/> also have what is wrong, so that editor
/// features work in it. A build leaves that out, so that an error doesn't cause others.
/// </summary>
internal static class BuildView
{
    public static async Task<(CsxFile File, Document Document)> GetAsync(Snapshot snapshot, CsxFile file, CancellationToken cancel)
    {
        var project = snapshot.ProjectOf(file);
        var clashes = await FindClashesAsync(snapshot, project, cancel);
        var hasErrors = file.Lowered.Diagnostics.Any(d => !d.IsWarning);

        var solution = snapshot.Solution;
        foreach (var other in snapshot.Files.Values.Where(f => f.Id.ProjectId == project.Id))
        {
            if (!clashes.Concern(other.Path) && !(hasErrors && other == file)) continue;
            var lowered = other.WithText(other.Text, project.OptionsFor(other.Path, Bodies.Valid) with { Clashes = clashes });
            solution = solution.WithDocumentText(other.Id, SourceText.From(lowered.Code.Text));
            if (other == file) file = lowered;
        }
        return (file, solution.GetDocument(file.Id)!);
    }

    private static async Task<NameClashes> FindClashesAsync(Snapshot snapshot, FibraProject project, CancellationToken cancel)
    {
        var types = project.Declarations.Values.SelectMany(d => d.Types).ToList();
        var components = types.Where(t => t.Kind == DeclaredType.Component).Select(t => t.Name).ToHashSet();
        if (await snapshot.Solution.GetProject(project.Id)!.GetCompilationAsync(cancel) is not { } compilation) return NameClashes.None;

        var inCSharp = compilation.GetSymbolsWithName(components.Contains, SymbolFilter.Type, cancel)
            .SelectMany(type => type.DeclaringSyntaxReferences)
            .Where(at => IsWritten(at.SyntaxTree))
            .Select(at => DeclaredType.From(at.GetSyntax(cancel), at.SyntaxTree.FilePath)).OfType<DeclaredType>();
        return NameClashes.Find(types.Concat(inCSharp));

        bool IsWritten(SyntaxTree tree) => snapshot.Solution.GetDocument(tree) is { } document and not SourceGeneratedDocument && snapshot.FileOf(document.Id) is null;
    }
}
