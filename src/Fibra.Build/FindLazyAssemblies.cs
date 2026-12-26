using Fibra.Compiler;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;

namespace Fibra.Build;

/// <summary>
/// Finds the assemblies that the app must not load at startup (spec 5.11): those with [Lazy] components, and those that
/// only they need.
/// </summary>
public sealed class FindLazyAssemblies : Microsoft.Build.Utilities.Task
{
    /// <summary>The app after compiling, or after publishing has split it, because only then it says which assemblies its code uses.</summary>
    [Required] public string App { get; set; } = "";

    /// <summary>The files that ship. .NET's reference assemblies don't say what the real ones need.</summary>
    [Required] public ITaskItem[] References { get; set; } = [];

    /// <summary>What SplitApp took out of the app.</summary>
    public ITaskItem[] Parts { get; set; } = [];

    /// <summary>The references and parts that load on demand. LoadedBy has the assemblies with [Lazy] components that need them.</summary>
    [Output] public ITaskItem[] Lazy { get; set; } = [];

    public override bool Execute()
    {
        var graph = new ReferenceGraph();
        var libraries = References.Where(IsLibrary).Concat(Parts).ToList();
        foreach (var library in libraries) graph.Add(library.GetMetadata("FullPath"));
        // The shared part loads with those that need it, as a package does.
        graph.Lazy.UnionWith(Parts.Select(NameOf).Where(name => name != SplitAssembly.Shared));
        if (graph.Lazy.Count == 0) return true;

        graph.Add(App);
        var startup = graph.Closure(Path.GetFileNameWithoutExtension(App));
        var loads = graph.Lazy.OrderBy(name => name, StringComparer.Ordinal).ToDictionary(name => name, graph.Closure);
        Lazy = libraries.Where(library => !startup.Contains(NameOf(library)))
            .Select(library => Describe(library, loads.Where(load => load.Value.Contains(NameOf(library))).Select(load => load.Key).ToList()))
            .OfType<ITaskItem>().ToArray();
        return !Log.HasLoggedErrors;
    }

    /// <summary>Null when no lazy assembly needs it. It may be there for reflection, so it stays at startup.</summary>
    private static ITaskItem? Describe(ITaskItem library, List<string> loadedBy)
    {
        if (loadedBy.Count == 0) return null;
        var item = new TaskItem(library);
        item.SetMetadata("LoadedBy", string.Join("|", loadedBy));
        return item;
    }

    private static string NameOf(ITaskItem library) => library.GetMetadata("Filename");

    private static bool IsLibrary(ITaskItem file) =>
        file.GetMetadata("Extension") == ".dll" && !NameOf(file).EndsWith(".resources", StringComparison.Ordinal);
}
