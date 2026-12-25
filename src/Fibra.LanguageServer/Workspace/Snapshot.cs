using System.Collections.Immutable;
using Fibra.Compiler;
using Fibra.Generator;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace Fibra.LanguageServer;

/// <summary>
/// A Roslyn solution in which every .csxm file has a C# document, kept up to date by lowering (spec 9.1). Immutable, so a
/// request keeps seeing the same code while the user types on.
/// </summary>
internal sealed record Snapshot(
    Solution Solution, ImmutableDictionary<string, CsxFile> Files, ImmutableDictionary<ProjectId, FibraProject> Projects)
{
    public static readonly StringComparer PathComparer = OperatingSystem.IsLinux() ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase;

    public CsxFile? FileOf(DocumentId id) => Files.Values.FirstOrDefault(file => file.Id == id);
    public FibraProject ProjectOf(CsxFile file) => Projects[file.Id.ProjectId];
    public Document DocumentOf(CsxFile file) => Solution.GetDocument(file.Id)!;

    /// <summary>The document as it would be with another version of the file.</summary>
    public Document DocumentWith(CsxFile file) => Solution.WithDocumentText(file.Id, SourceText.From(file.Code.Text)).GetDocument(file.Id)!;

    public static async Task<Snapshot> CreateAsync(Solution solution, CancellationToken cancel)
    {
        var snapshot = new Snapshot(solution, ImmutableDictionary.Create<string, CsxFile>(PathComparer), ImmutableDictionary<ProjectId, FibraProject>.Empty);
        // Libraries first, because the projects that use them need to know their components.
        foreach (var id in solution.GetProjectDependencyGraph().GetTopologicallySortedProjects(cancel))
            snapshot = await snapshot.AddProjectAsync(id, cancel);
        return snapshot;
    }

    private async Task<Snapshot> AddProjectAsync(ProjectId id, CancellationToken cancel)
    {
        var project = FibraTooling.UseOwn(Solution.GetProject(id)!);
        var files = project.AdditionalDocuments.Where(d => d.FilePath is { } path && IsCsxm(path) && !Files.ContainsKey(path)).ToList();
        if (files.Count == 0) return this with { Solution = project.Solution };

        var lazyDocument = DocumentId.CreateNewId(id);
        var state = new FibraProject(
            id, ProjectSettings.Read(project.AnalyzerOptions.AnalyzerConfigOptionsProvider.GlobalOptions), FibraTooling.ParseOptions(project), lazyDocument,
            ImmutableSortedDictionary<string, FileDeclarations>.Empty, await FindLibraryComponentsAsync(project, cancel));

        var solution = project.Solution.AddDocument(lazyDocument, "LazyAssembly.g.cs", "");
        var added = Files.ToBuilder();
        foreach (var file in files)
        {
            var text = await file.GetTextAsync(cancel);
            var documentId = DocumentId.CreateNewId(id);
            solution = solution.AddDocument(documentId, file.Name + ".g.cs", "", filePath: file.FilePath + ".g.cs");
            state = state.WithFile(file.FilePath!, text);
            added[file.FilePath!] = new(file.FilePath!, documentId, text, Lowering.Lower("", state.OptionsFor(file.FilePath!)));
        }
        return new Snapshot(solution, added.ToImmutable(), Projects).LowerAll(state);
    }

    public async Task<Snapshot> WithTextAsync(string path, SourceText text, CancellationToken cancel)
    {
        if (!Files.TryGetValue(path, out var file))
        {
            var solution = Solution.GetDocumentIdsWithFilePath(path).Aggregate(Solution, (s, id) =>
                s.ContainsAdditionalDocument(id) ? s.WithAdditionalDocumentText(id, text) : s.WithDocumentText(id, text));
            return this with { Solution = solution };
        }
        var before = ProjectOf(file);
        var after = before.WithFile(file.Path, text);
        var updated = this with { Files = Files.SetItem(path, file with { Text = text }) };
        return after.HasSameIndex(before)
            ? updated.Lower(after, updated.Files[path])
            : await updated.LowerAll(after).LowerDependentsAsync(after.Id, cancel);
    }

    private async Task<Snapshot> LowerDependentsAsync(ProjectId changed, CancellationToken cancel)
    {
        var snapshot = this;
        var graph = Solution.GetProjectDependencyGraph();
        var dependents = graph.GetProjectsThatTransitivelyDependOnThisProject(changed);
        foreach (var id in graph.GetTopologicallySortedProjects(cancel).Where(dependents.Contains))
        {
            if (!snapshot.Projects.TryGetValue(id, out var project)) continue;
            var components = await FindLibraryComponentsAsync(snapshot.Solution.GetProject(id)!, cancel);
            if (!components.Equals(project.LibraryComponents)) snapshot = snapshot.LowerAll(project with { LibraryComponents = components });
        }
        return snapshot;
    }

    private Snapshot LowerAll(FibraProject project) =>
        Files.Values.Where(file => file.Id.ProjectId == project.Id).Aggregate(this, (snapshot, file) => snapshot.Lower(project, file));

    private Snapshot Lower(FibraProject project, CsxFile file)
    {
        var lowered = file.WithText(file.Text, project.OptionsFor(file.Path));
        var solution = Solution.WithDocumentText(file.Id, SourceText.From(lowered.Code.Text))
            .WithDocumentText(project.LazyDocument, project.LazyAssemblyCode);
        return new(solution, Files.SetItem(file.Path, lowered), Projects.SetItem(project.Id, project));
    }

    private static async Task<ComponentIndex> FindLibraryComponentsAsync(Project project, CancellationToken cancel) =>
        await project.GetCompilationAsync(cancel) is { } compilation ? LibraryComponents.Find(compilation) : ComponentIndex.Empty;

    public static bool IsCsxm(string path) => path.EndsWith(".csxm", StringComparison.OrdinalIgnoreCase);
}
