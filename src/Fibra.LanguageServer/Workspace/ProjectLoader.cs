using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.MSBuild;

namespace Fibra.LanguageServer;

/// <summary>Opens the Fibra projects below the editor's folders, along with the projects they refer to.</summary>
internal sealed class ProjectLoader(Action<string> log)
{
    private static readonly string[] SkippedFolders = ["bin", "obj", "node_modules"];

    public async Task<Solution> LoadAsync(IEnumerable<string> folders, CancellationToken cancel)
    {
        var workspace = MSBuildWorkspace.Create();
        using var _ = workspace.RegisterWorkspaceFailedHandler(failure => log($"{failure.Diagnostic.Kind}: {failure.Diagnostic.Message}"));
        foreach (var path in folders.Select(Path.GetFullPath).SelectMany(FindProjects).Distinct(Snapshot.PathComparer))
        {
            if (workspace.CurrentSolution.Projects.Any(p => Snapshot.PathComparer.Equals(p.FilePath, path))) continue;
            try { await workspace.OpenProjectAsync(path, cancellationToken: cancel); }
            catch (Exception error) when (error is not OperationCanceledException) { log($"Can't open {path}. {error}"); }
        }
        return workspace.CurrentSolution;
    }

    /// <summary>The projects that have .csxm files.</summary>
    private static IEnumerable<string> FindProjects(string folder)
    {
        var files = Files(folder).ToList();
        var csxFolders = files.Where(Snapshot.IsCsxm).Select(Path.GetDirectoryName).ToHashSet(Snapshot.PathComparer);
        return files.Where(file => file.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase))
            .Where(project => csxFolders.Any(csx => IsBelow(csx!, Path.GetDirectoryName(project)!)));
    }

    private static IEnumerable<string> Files(string folder) => Directory.EnumerateFiles(folder).Concat(
        Directory.EnumerateDirectories(folder).Where(IsSearched).SelectMany(Files));

    private static bool IsSearched(string folder) =>
        Path.GetFileName(folder) is var name && !name.StartsWith('.') && !SkippedFolders.Contains(name, Snapshot.PathComparer);

    /// <summary>What a build writes doesn't change the projects, except for the list of restored packages.</summary>
    public static bool IsBuildOutput(string path) => Path.GetFileName(path) != "project.assets.json"
        && path.Split('/', '\\').SkipLast(1).Any(folder => SkippedFolders.Contains(folder, Snapshot.PathComparer));

    private static bool IsBelow(string folder, string parent) =>
        !Path.GetRelativePath(parent, folder).StartsWith("..", StringComparison.Ordinal);
}
