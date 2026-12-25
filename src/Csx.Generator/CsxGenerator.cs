using System.Text;
using Csx.Compiler;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;

namespace Csx.Generator;

/// <summary>Lowers every .csxm file of a project to C# (spec 6.2).</summary>
[Generator]
public sealed class CsxGenerator : IIncrementalGenerator
{
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var files = context.AdditionalTextsProvider
            .Where(file => file.Path.EndsWith(".csxm", StringComparison.OrdinalIgnoreCase));

        var settings = context.AnalyzerConfigOptionsProvider.Select((options, _) => ProjectSettings.Read(options.GlobalOptions));

        var parseOptions = context.ParseOptionsProvider.Select((options, _) => (CSharpParseOptions)options);

        var ownComponents = files.Combine(parseOptions)
            .SelectMany((input, cancel) => Lowering.FindComponents(Text(input.Left, cancel), input.Right))
            .Collect();
        context.RegisterSourceOutput(ownComponents.Select((found, _) => found.Any(c => c.IsLazy)), (output, isLazy) =>
        {
            if (isLazy) output.AddSource("LazyAssembly.g.cs", Lowering.LazyAssemblyCode);
        });

        var components = ownComponents
            .Combine(context.CompilationProvider.Select((compilation, _) => LibraryComponents.Find(compilation)))
            .Select((both, _) => new ComponentIndex(both.Left).Concat(both.Right));

        var inputs = files.Combine(components).Combine(settings).Combine(parseOptions);
        context.RegisterSourceOutput(inputs, (output, input) =>
        {
            var (((file, index), project), options) = input;
            Generate(output, file, new(
                file.Path, project.DefaultNamespace(file.Path), index,
                project.IsDesignTime ? Bodies.None : Bodies.Valid, options), project);
        });
    }

    private static void Generate(SourceProductionContext output, AdditionalText file, LoweringOptions options, ProjectSettings project)
    {
        var source = file.GetText(output.CancellationToken) ?? SourceText.From("");
        var result = Lowering.Lower(source.ToString(), options);
        foreach (var error in result.Diagnostics)
        {
            var location = Location.Create(file.Path, error.Span, source.Lines.GetLinePositionSpan(error.Span));
            output.ReportDiagnostic(Diagnostic.Create(Descriptor(error), location, error.Message));
        }
        var hintName = project.RelativePath(file.Path).Replace('/', '.');
        output.AddSource(hintName + ".g.cs", SourceText.From(result.Code, Encoding.UTF8));
    }

    private static DiagnosticDescriptor Descriptor(CsxDiagnostic diagnostic) => new(
        diagnostic.Id, "CSX", "{0}", "Csx", diagnostic.IsWarning ? DiagnosticSeverity.Warning : DiagnosticSeverity.Error, isEnabledByDefault: true);

    private static string Text(AdditionalText file, CancellationToken cancel) => file.GetText(cancel)?.ToString() ?? "";
}
