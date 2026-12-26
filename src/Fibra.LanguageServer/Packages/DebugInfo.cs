using System.IO.Compression;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using Fibra.LanguageServer.Workspaces;

namespace Fibra.LanguageServer.Packages;

/// <summary>A source file as a PDB describes it.</summary>
/// <param name="Path">Where it was when the package was built.</param>
/// <param name="Embedded">Its content, if the PDB has it.</param>
/// <param name="Url">From Source Link: where its content can be downloaded.</param>
internal sealed record SourceDocument(string Path, byte[] Hash, Guid HashAlgorithm, byte[]? Embedded, string? Url);

/// <summary>Reads the PDB that's inside a DLL or next to it.</summary>
internal sealed class DebugInfo : IDisposable
{
    // From the Portable PDB specification.
    private static readonly Guid EmbeddedSource = new("0E8A571B-6926-466E-B4AD-8AB04611F5FE");
    private static readonly Guid SourceLinkMap = new("CC110556-A091-4D38-9FEC-25AB9A351A6A");
    private static readonly Guid TypeDocuments = new("932E74BC-DBA9-4478-8D46-0F32A7BAB3D3");

    private readonly PEReader _assembly;
    private readonly MetadataReaderProvider _provider;
    private readonly MetadataReader _types, _pdb;

    private DebugInfo(PEReader assembly, MetadataReaderProvider provider) =>
        (_assembly, _provider, _types, _pdb) = (assembly, provider, assembly.GetMetadataReader(), provider.GetMetadataReader());

    /// <summary>Null when there's no PDB that belongs to the DLL.</summary>
    public static DebugInfo? Open(string assemblyPath)
    {
        var assembly = new PEReader(File.OpenRead(assemblyPath));
        try
        {
            if (assembly.TryOpenAssociatedPortablePdb(assemblyPath, path => File.Exists(path) ? File.OpenRead(path) : null, out var provider, out _))
                return new(assembly, provider!);
        }
        catch (Exception error) when (error is BadImageFormatException or IOException) { }
        assembly.Dispose();
        return null;
    }

    /// <summary>The files that a type is written in, .csxm files first.</summary>
    public IEnumerable<SourceDocument> DocumentsOf(string typeName)
    {
        var found = _types.TypeDefinitions.Where(type => NameOf(type) == typeName).SelectMany(DocumentsOf).Distinct();
        return [.. found.Select(OriginalOf).Distinct().Select(Describe).OrderBy(d => Snapshot.IsCsxm(d.Path) ? 0 : 1)];
    }

    private string NameOf(TypeDefinitionHandle handle)
    {
        var type = _types.GetTypeDefinition(handle);
        var name = _types.GetString(type.Name);
        if (type.GetDeclaringType() is { IsNil: false } outer) return $"{NameOf(outer)}+{name}";
        return type.Namespace.IsNil ? name : $"{_types.GetString(type.Namespace)}.{name}";
    }

    /// <summary>Where its methods have their code. The PDB lists the files of a type without any.</summary>
    private IEnumerable<DocumentHandle> DocumentsOf(TypeDefinitionHandle handle)
    {
        var type = _types.GetTypeDefinition(handle);
        foreach (var method in type.GetMethods())
        {
            var debug = _pdb.GetMethodDebugInformation(method);
            if (!debug.Document.IsNil) yield return debug.Document;
            else if (!debug.SequencePointsBlob.IsNil)
                foreach (var point in debug.GetSequencePoints()) yield return point.Document;
        }
        if (InfoOf(handle, TypeDocuments) is { } list)
        {
            var reader = _pdb.GetBlobReader(list);
            while (reader.RemainingBytes > 0) yield return MetadataTokens.DocumentHandle(reader.ReadCompressedInteger());
        }
        foreach (var nested in type.GetNestedTypes().SelectMany(DocumentsOf)) yield return nested;
    }

    /// <summary>"Card.csxm" for "Card.csxm.g.cs", which has the code that no #line directive ties to the original.</summary>
    private DocumentHandle OriginalOf(DocumentHandle document)
    {
        const string generated = ".g.cs";
        var name = NameOf(document);
        if (!name.EndsWith(".csxm" + generated, StringComparison.OrdinalIgnoreCase)) return document;
        var original = FileName(name[..^generated.Length]);
        // More than one has the same name in different folders: whichever declares the type is the right one.
        return _pdb.Documents.FirstOrDefault(d => FileName(NameOf(d)) == original, document);
    }

    private string NameOf(DocumentHandle document) => _pdb.GetString(_pdb.GetDocument(document).Name);

    /// <summary>The path may be from another operating system.</summary>
    public static string FileName(string path) => path[(path.LastIndexOfAny(['/', '\\']) + 1)..];

    private SourceDocument Describe(DocumentHandle handle)
    {
        var document = _pdb.GetDocument(handle);
        var path = NameOf(handle);
        return new(path, _pdb.GetBlobBytes(document.Hash), _pdb.GetGuid(document.HashAlgorithm),
            InfoOf(handle, EmbeddedSource) is { } embedded ? Unpack(_pdb.GetBlobBytes(embedded)) : null,
            InfoOf(EntityHandle.ModuleDefinition, SourceLinkMap) is { } links ? SourceLink.FindUrl(_pdb.GetBlobBytes(links), path) : null);
    }

    private BlobHandle? InfoOf(EntityHandle parent, Guid kind)
    {
        foreach (var handle in _pdb.GetCustomDebugInformation(parent))
            if (_pdb.GetCustomDebugInformation(handle) is var info && _pdb.GetGuid(info.Kind) == kind) return info.Value;
        return null;
    }

    /// <summary>The first four bytes are the size, if it's compressed, or 0.</summary>
    private static byte[] Unpack(byte[] blob)
    {
        if (BitConverter.ToInt32(blob, 0) == 0) return blob[4..];
        using var unpacked = new MemoryStream();
        using (var deflate = new DeflateStream(new MemoryStream(blob, 4, blob.Length - 4), CompressionMode.Decompress)) deflate.CopyTo(unpacked);
        return unpacked.ToArray();
    }

    public void Dispose()
    {
        _provider.Dispose();
        _assembly.Dispose();
    }
}
