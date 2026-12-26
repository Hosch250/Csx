using System.Text;
using Fibra.Compiler;
using Fibra.Compiler.Css;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace Fibra.Generator;

/// <summary>For each .module.css file, writes a class with its class names (spec 5.12). Fibra.Build writes the CSS that matches.</summary>
[Generator]
public sealed class StylesGenerator : IIncrementalGenerator
{
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var files = context.AdditionalTextsProvider.Where(file => CssFiles.IsModule(file.Path));
        var settings = context.AnalyzerConfigOptionsProvider.Select((options, _) => ProjectSettings.Read(options.GlobalOptions));

        context.RegisterSourceOutput(files.Combine(settings), (output, input) =>
        {
            var (file, project) = input;
            var source = file.GetText(output.CancellationToken) ?? SourceText.From("");
            var (code, diagnostics) = StylesWriter.Write(file.Path, source.ToString(), project);
            output.Report(diagnostics, file.Path, source);
            output.AddSource(project.HintName(file.Path), SourceText.From(code, Encoding.UTF8));
        });
    }
}
