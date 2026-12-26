using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;

namespace Fibra.Build;

/// <summary>Finds the CSS bundles of libraries that load on demand (spec 5.12).</summary>
public sealed class FindLazyCss : Microsoft.Build.Utilities.Task
{
    /// <summary>One for each library with CSS, from a project or a package.</summary>
    [Required] public ITaskItem[] Bundles { get; set; } = [];

    /// <summary>What FindLazyAssemblies found.</summary>
    [Required] public ITaskItem[] LazyAssemblies { get; set; } = [];

    /// <summary>With LoadedBy, as in LazyAssemblies.</summary>
    [Output] public ITaskItem[] LazyBundles { get; set; } = [];

    public override bool Execute()
    {
        LazyBundles = (from bundle in Bundles
                       let library = LazyAssemblies.FirstOrDefault(assembly => IsFrom(bundle, assembly))
                       where library is not null
                       select WithLoadedBy(bundle, library.GetMetadata("LoadedBy"))).ToArray();
        return true;
    }

    /// <summary>A bundle only names the package, which can differ from the assembly.</summary>
    private static bool IsFrom(ITaskItem bundle, ITaskItem assembly)
    {
        var source = bundle.GetMetadata("SourceId");
        if (Same(source, assembly.GetMetadata("NuGetPackageId")) || Same(source, assembly.GetMetadata("Filename"))) return true;
        var project = assembly.GetMetadata("MSBuildSourceProjectFile");
        return project != "" && bundle.GetMetadata("FullPath").StartsWith(Path.GetDirectoryName(project) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private static ITaskItem WithLoadedBy(ITaskItem bundle, string loadedBy)
    {
        var item = new TaskItem(bundle);
        item.SetMetadata("LoadedBy", loadedBy);
        return item;
    }
}
