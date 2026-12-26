using Fibra.Compiler.Css;

namespace Fibra.LanguageServer.Workspaces;

/// <summary>
/// Which changes on disk can matter to the projects. An editor may report more than the server asked for: Rider also
/// reports folders, and what is outside of the solution. Loading the projects again takes a while, so that has to be rare.
/// </summary>
internal static class FileChanges
{
    private static readonly string[] Watched = ["csxm", "cs", "module.css", "csproj", "props", "targets", "editorconfig"];

    /// <summary>Asks the editor to report what the server reads from disk. The second pattern is for restored packages.</summary>
    public static readonly object Registration = new
    {
        registrations = new[]
        {
            new
            {
                id = "files",
                method = "workspace/didChangeWatchedFiles",
                registerOptions = new { watchers = new[] { $"**/*.{{{string.Join(',', Watched)}}}", "**/obj/project.assets.json" }.Select(pattern => new { globPattern = pattern }) },
            },
        },
    };

    /// <param name="hasFilesIn">Whether the projects have files in a folder, which may be gone from the disk.</param>
    public static bool Matters(string path, IEnumerable<string> roots, Func<string, bool> hasFilesIn)
    {
        var isPackageList = Path.GetFileName(path) == "project.assets.json";
        if (roots.FirstOrDefault(root => ProjectLoader.IsBelow(path, root)) is not { } root) return IsWatched(path);
        var folders = Path.GetRelativePath(root, isPackageList ? Path.GetDirectoryName(path)! : path).Split('/', '\\').SkipLast(1);
        if (!folders.All(ProjectLoader.IsSearched)) return false;
        return isPackageList || IsWatched(path)
            || ProjectLoader.IsSearched(path) && (hasFilesIn(path) || Directory.Exists(path) && ProjectLoader.Files(path).Any(IsWatched));
    }

    public static bool IsCode(string path) => Snapshot.IsCsxm(path) || CssFiles.IsModule(path) || path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase);

    private static bool IsWatched(string path) => Watched.Any(end => path.EndsWith("." + end, StringComparison.OrdinalIgnoreCase));
}
