using System.Collections.Immutable;
using Fibra.Analyzers;
using Fibra.Generator;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Fibra.LanguageServer;

/// <summary>
/// The Fibra generators and analyzers, from the server itself. Those that a project refers to aren't loaded: the server
/// lowers .csxm files itself, and a loaded file would be locked, so that this repo couldn't be built.
/// </summary>
internal sealed class FibraTooling : AnalyzerReference
{
    private static readonly FibraTooling Instance = new();
    private static readonly string[] Replaced = ["Fibra.Generator.dll", "Fibra.Compiler.dll", "Fibra.Analyzers.dll", "Fibra.CodeFixes.dll"];

    public static readonly ImmutableArray<DiagnosticAnalyzer> Analyzers =
    [
        new RulesOfHooksAnalyzer(), new ExhaustiveDepsAnalyzer(), new LazyAssemblyAnalyzer(), new AsyncEffectAnalyzer(), new AsyncTransitionAnalyzer(),
        new ListKeyAnalyzer(), new MutableStateAnalyzer(), new SetterAnalyzer(),
    ];

    private static readonly ImmutableArray<ISourceGenerator> Generators =
        [new ContextGenerator().AsSourceGenerator(), new LazyGenerator().AsSourceGenerator(), new StylesGenerator().AsSourceGenerator()];

    public override string? FullPath => null;
    public override object Id => nameof(FibraTooling);
    public override ImmutableArray<DiagnosticAnalyzer> GetAnalyzers(string language) => Analyzers;
    public override ImmutableArray<DiagnosticAnalyzer> GetAnalyzersForAllLanguages() => Analyzers;
    public override ImmutableArray<ISourceGenerator> GetGenerators(string language) => Generators;
    public override ImmutableArray<ISourceGenerator> GetGeneratorsForAllLanguages() => Generators;

    /// <summary>Makes a project use these. One without Fibra stays as it is.</summary>
    public static Project UseOwn(Project project)
    {
        var replaced = project.AnalyzerReferences.Where(r => Replaced.Contains(Path.GetFileName(r.FullPath))).ToList();
        if (replaced.Count == 0) return project;
        return project.WithAnalyzerReferences(project.AnalyzerReferences.Except(replaced).Append(Instance))
            .WithParseOptions(ParseOptions(project));
    }

    /// <summary>With documentation comments, which a project that doesn't write a documentation file ignores.</summary>
    public static CSharpParseOptions ParseOptions(Project project) =>
        ((CSharpParseOptions)project.ParseOptions!).WithDocumentationMode(DocumentationMode.Parse);
}
