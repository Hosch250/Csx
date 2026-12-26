using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;

namespace Fibra.Build;

/// <summary>
/// Lists the files that load together with each assembly that has [Lazy] components. The app gets the lists as
/// environment variables, which host.js reads: they're written after the addresses of the CSS files are known.
/// </summary>
public sealed class DescribeLazyFiles : Microsoft.Build.Utilities.Task
{
    [Required] public ITaskItem[] LazyAssemblies { get; set; } = [];
    public ITaskItem[] LazyBundles { get; set; } = [];

    /// <summary>The bundles' addresses. AssetFile has the bundle.</summary>
    public ITaskItem[] BundleEndpoints { get; set; } = [];

    /// <summary>Files that aren't there any more, because nothing used them.</summary>
    public string[] Trimmed { get; set; } = [];

    [Output] public ITaskItem[] Variables { get; set; } = [];

    public override bool Execute()
    {
        var files = LazyAssemblies.Select(a => (File: a.GetMetadata("Filename") + ".wasm", LoadedBy: a.GetMetadata("LoadedBy")))
            .Concat(from endpoint in BundleEndpoints
                    from bundle in LazyBundles
                    where bundle.ItemSpec == endpoint.GetMetadata("AssetFile")
                    select (File: endpoint.ItemSpec, LoadedBy: bundle.GetMetadata("LoadedBy")));
        Variables = (from file in files.Distinct()
                     where !Trimmed.Contains(file.File)
                     from assembly in file.LoadedBy.Split('|')
                     group file.File by assembly into load
                     select Variable(load.Key, load)).ToArray();
        return true;
    }

    private static ITaskItem Variable(string assembly, IEnumerable<string> files)
    {
        var item = new TaskItem("FIBRA_LAZY_" + assembly);
        item.SetMetadata("Value", string.Join("|", files));
        return item;
    }
}
