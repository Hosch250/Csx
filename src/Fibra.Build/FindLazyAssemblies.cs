using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using Microsoft.Build.Framework;

namespace Fibra.Build;

/// <summary>Finds the references with [Lazy] components, which the app must not load at startup (spec 5.11).</summary>
public sealed class FindLazyAssemblies : Microsoft.Build.Utilities.Task
{
    [Required] public ITaskItem[] References { get; set; } = [];

    /// <summary>Their file names, as the WebAssembly SDK wants them: "Reports.wasm".</summary>
    [Output] public string[] LazyFiles { get; set; } = [];

    public override bool Execute()
    {
        LazyFiles = References.Select(r => r.GetMetadata("FullPath")).Where(HasLazyAttribute)
            .Select(path => Path.GetFileNameWithoutExtension(path) + ".wasm").Distinct().ToArray();
        return !Log.HasLoggedErrors;
    }

    /// <summary>Reads only the metadata. The assembly isn't loaded.</summary>
    private static bool HasLazyAttribute(string path)
    {
        using var file = new PEReader(File.OpenRead(path));
        if (!file.HasMetadata) return false;
        var metadata = file.GetMetadataReader();
        if (!metadata.IsAssembly) return false;
        return metadata.GetAssemblyDefinition().GetCustomAttributes()
            .Select(handle => metadata.GetCustomAttribute(handle).Constructor)
            .Where(constructor => constructor.Kind == HandleKind.MemberReference)
            .Select(constructor => metadata.GetMemberReference((MemberReferenceHandle)constructor).Parent)
            .Where(type => type.Kind == HandleKind.TypeReference)
            .Select(type => metadata.GetTypeReference((TypeReferenceHandle)type))
            .Any(type => metadata.StringComparer.Equals(type.Name, "LazyAssemblyAttribute") && metadata.StringComparer.Equals(type.Namespace, "Fibra"));
    }
}
