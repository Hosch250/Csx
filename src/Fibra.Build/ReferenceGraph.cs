using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace Fibra.Build;

/// <summary>What each assembly refers to, read from its metadata. No assembly is loaded.</summary>
internal sealed class ReferenceGraph
{
    private readonly Dictionary<string, HashSet<string>> _references = [with(StringComparer.OrdinalIgnoreCase)];

    /// <summary>The assemblies with [Lazy] components.</summary>
    public HashSet<string> Lazy { get; } = [with(StringComparer.OrdinalIgnoreCase)];

    public void Add(string path)
    {
        using var file = new PEReader(File.OpenRead(path));
        if (!file.HasMetadata) return;
        var metadata = file.GetMetadataReader();
        if (!metadata.IsAssembly) return;
        var name = Path.GetFileNameWithoutExtension(path);
        _references[name] = new(metadata.AssemblyReferences.Select(r => metadata.GetString(metadata.GetAssemblyReference(r).Name)), StringComparer.OrdinalIgnoreCase);
        if (HasLazyAttribute(metadata)) Lazy.Add(name);
    }

    /// <summary>
    /// The assembly and all that it needs, without what lazy components in it need: those load it themselves.
    /// </summary>
    public HashSet<string> Closure(string root)
    {
        var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { root };
        var waiting = new Stack<string>(found);
        while (waiting.Count > 0)
        {
            if (!_references.TryGetValue(waiting.Pop(), out var references)) continue;
            foreach (var name in references)
                if (_references.ContainsKey(name) && !Lazy.Contains(name) && found.Add(name)) waiting.Push(name);
        }
        return found;
    }

    private static bool HasLazyAttribute(MetadataReader metadata) => metadata.GetAssemblyDefinition().GetCustomAttributes()
        .Select(handle => metadata.GetCustomAttribute(handle).Constructor)
        .Where(constructor => constructor.Kind == HandleKind.MemberReference)
        .Select(constructor => metadata.GetMemberReference((MemberReferenceHandle)constructor).Parent)
        .Where(type => type.Kind == HandleKind.TypeReference)
        .Select(type => metadata.GetTypeReference((TypeReferenceHandle)type))
        .Any(type => metadata.StringComparer.Equals(type.Name, "LazyAssemblyAttribute") && metadata.StringComparer.Equals(type.Namespace, "Fibra"));
}
