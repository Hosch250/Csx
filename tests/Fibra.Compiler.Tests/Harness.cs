using Fibra.Analyzers;
using Fibra.Generator;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

namespace Fibra.Compiler.Tests;

/// <summary>Compiles .csxm source as a project build does: generator, C# compiler, analyzers.</summary>
internal static class Harness
{
    private const string Directory = "/app/";
    private const string GlobalUsings = """
        global using System; global using System.Collections.Generic; global using System.Linq;
        global using System.Threading.Tasks; global using Fibra; global using Fibra.Browser; global using static Fibra.State; global using static Fibra.FormHooks;
        """;

    private static readonly MetadataReference[] References =
        ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
        .Select(path => (MetadataReference)MetadataReference.CreateFromFile(path)).ToArray();

    public sealed record Result(Compilation Compilation, IReadOnlyList<Diagnostic> Diagnostics);

    /// <summary>
    /// Checks that the errors and warnings are exactly these, in order. "[|" and "|]" in the source mark where each is.
    /// </summary>
    public static async Task Expect(string markedSource, params string[] ids)
    {
        var (source, spans) = ReadMarks(markedSource);
        var text = SourceText.From(source);
        var expected = ids.Zip(spans, (id, span) => $"{id} {text.Lines.GetLinePositionSpan(span)}").ToList();
        Assert.Equal(ids.Length, spans.Count);

        var result = await Compile(new() { ["Test.csxm"] = source });
        var actual = result.Diagnostics.Select(d => (d.Id, Span: d.Location.GetMappedLineSpan(), Text: d.ToString()))
            .OrderBy(d => d.Span.StartLinePosition).ToList();
        Assert.True(expected.SequenceEqual(actual.Select(d => $"{d.Id} {d.Span.Span}")) && actual.All(d => d.Span.Path.EndsWith("Test.csxm")),
            $"Expected:\n{string.Join("\n", expected)}\nActual:\n{string.Join("\n", actual.Select(d => $"{d.Id} {d.Span.Span} {d.Text}"))}");
    }

    public static async Task<Result> Compile(
        Dictionary<string, string> files, bool designTime = false, string assemblyName = "App", OutputKind kind = OutputKind.DynamicallyLinkedLibrary,
        bool splitsLazy = false, params MetadataReference[] libraries)
    {
        var options = new CSharpParseOptions(LanguageVersion.Preview, DocumentationMode.Diagnose);
        var trees = files.Where(f => f.Key.EndsWith(".cs")).Select(f => CSharpSyntaxTree.ParseText(f.Value, options, f.Key))
            .Append(CSharpSyntaxTree.ParseText(GlobalUsings, options, "Usings.cs"));
        var compilation = CSharpCompilation.Create(assemblyName, trees, [.. References, .. libraries],
            new(kind, nullableContextOptions: NullableContextOptions.Enable,
                // Only generated code has to be free of it.
                specificDiagnosticOptions: [new("CS1591", ReportDiagnostic.Suppress)]));

        var driver = CSharpGeneratorDriver.Create(
            [new CsxGenerator().AsSourceGenerator(), new ContextGenerator().AsSourceGenerator(), new LazyGenerator().AsSourceGenerator(),
                new StylesGenerator().AsSourceGenerator()],
            files.Where(f => !f.Key.EndsWith(".cs")).Select(f => new AdditionalFile(Directory + f.Key, f.Value)),
            options, new ProjectOptions(designTime, splitsLazy));
        driver.RunGeneratorsAndUpdateCompilation(compilation, out var output, out var generatorDiagnostics);

        var analyzed = await output.WithAnalyzers([new RulesOfHooksAnalyzer(), new ExhaustiveDepsAnalyzer(), new LazyAssemblyAnalyzer(),
            new AsyncEffectAnalyzer(), new AsyncTransitionAnalyzer(), new ListKeyAnalyzer(), new MutableStateAnalyzer(), new SetterAnalyzer()]).GetAllDiagnosticsAsync();
        var diagnostics = generatorDiagnostics.Concat(analyzed).Where(d => d.Severity >= DiagnosticSeverity.Warning || d.Id.StartsWith("CSX"));
        return new(output, diagnostics.ToList());
    }

    private static (string Source, List<TextSpan> Spans) ReadMarks(string marked)
    {
        var spans = new List<TextSpan>();
        while (marked.IndexOf("[|", StringComparison.Ordinal) is >= 0 and var start)
        {
            marked = marked.Remove(start, 2);
            var end = marked.IndexOf("|]", StringComparison.Ordinal);
            marked = marked.Remove(end, 2);
            spans.Add(TextSpan.FromBounds(start, end));
        }
        return (marked, spans);
    }

    private sealed class AdditionalFile(string path, string text) : AdditionalText
    {
        public override string Path => path;
        public override SourceText GetText(CancellationToken cancellationToken = default) => SourceText.From(text);
    }

    private sealed class ProjectOptions(bool designTime, bool splitsLazy) : AnalyzerConfigOptionsProvider
    {
        public override AnalyzerConfigOptions GlobalOptions { get; } = new Values(new()
        {
            ["build_property.RootNamespace"] = "App",
            ["build_property.AssemblyName"] = "App",
            ["build_property.ProjectDir"] = Directory,
            ["build_property.DesignTimeBuild"] = designTime ? "true" : "",
            ["build_property.FibraSplitsLazyCode"] = splitsLazy ? "true" : "false",
        });
        public override AnalyzerConfigOptions GetOptions(SyntaxTree tree) => new Values([]);
        public override AnalyzerConfigOptions GetOptions(AdditionalText textFile) => new Values([]);
    }

    private sealed class Values(Dictionary<string, string> values) : AnalyzerConfigOptions
    {
        public override bool TryGetValue(string key, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out string? value) =>
            values.TryGetValue(key, out value);
    }
}
