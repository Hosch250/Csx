using System.Text;
using Fibra.Compiler;
using Fibra.LanguageServer.Features;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Emit;
using Microsoft.CodeAnalysis.Text;

namespace Fibra.LanguageServer.Tests;

/// <summary>
/// A library as an app gets it from NuGet: a DLL, and a PDB from a build on another computer. The marks in its files say
/// where a declaration is.
/// </summary>
internal sealed class TestPackage : IDisposable
{
    public const string BuildFolder = "Z:\\built\\";
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("fibra-package");
    private readonly Dictionary<string, TextSpan> _marks = [];

    public string AssemblyPath => Path.Combine(_folder.FullName, "Acme.dll");
    public MetadataReference Reference => MetadataReference.CreateFromFile(AssemblyPath);

    public TestPackage(bool withPdb, params (string Name, string Marked)[] files)
    {
        var options = new CSharpParseOptions(LanguageVersion.Preview);
        var trees = new List<SyntaxTree>
        {
            CSharpSyntaxTree.ParseText(TestWorkspace.GlobalUsings, options, "Usings.cs", Encoding.UTF8),
            CSharpSyntaxTree.ParseText(Lowering.LazyAssemblyCode, options, "Lazy.cs", Encoding.UTF8),
        };
        var embedded = new List<EmbeddedText>();
        foreach (var (name, marked) in files)
        {
            var (text, _, spans) = TestWorkspace.ReadMarks(marked);
            if (spans.Count > 0) _marks[name] = spans[0];
            var path = BuildFolder + name;
            var isCsxm = name.EndsWith(".csxm");
            var code = isCsxm ? Lowering.Lower(text, new(path, "Acme", ComponentIndex.Empty)).Code : text;
            trees.Add(CSharpSyntaxTree.ParseText(code, options, isCsxm ? path + ".g.cs" : path, Encoding.UTF8));
            embedded.Add(EmbeddedText.FromSource(path, SourceText.From(text, Encoding.UTF8, SourceHashAlgorithm.Sha256)));
        }
        var compilation = CSharpCompilation.Create("Acme", trees, TestWorkspace.References,
            new(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        using var assembly = File.Create(AssemblyPath);
        var result = withPdb
            ? compilation.Emit(assembly, options: new EmitOptions(debugInformationFormat: DebugInformationFormat.Embedded), embeddedTexts: embedded)
            : compilation.Emit(assembly);
        Assert.Empty(result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error));
    }

    /// <summary>Where go to definition leads from the caret in an app's file.</summary>
    public async Task<SourceSpan?> FindFromAsync(string marked)
    {
        var workspace = await TestWorkspace.CreateAsync([Reference], ("Test.csxm", marked));
        var symbol = await SymbolFinding.FindAsync(workspace.Snapshot, workspace.File, workspace.Caret, default);
        return (await SymbolFinding.DefinitionsAsync(workspace.Snapshot, symbol!, default)).SingleOrDefault();
    }

    /// <summary>Checks that it leads to the mark in the package's file.</summary>
    public async Task ExpectAsync(string name, string marked)
    {
        var found = await FindFromAsync(marked);
        Assert.NotNull(found);
        Assert.Equal((name, _marks[name]), (Path.GetFileName(found.Path), found.Span));
        Assert.Equal(found.Text.ToString(), await File.ReadAllTextAsync(found.Path));
        Assert.True(File.GetAttributes(found.Path).HasFlag(FileAttributes.ReadOnly));
    }

    public void Dispose() => _folder.Delete(recursive: true);
}
