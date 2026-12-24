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
    private sealed record ProjectSettings(string RootNamespace, string Directory, bool IsDesignTime);

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var files = context.AdditionalTextsProvider
            .Where(file => file.Path.EndsWith(".csxm", StringComparison.OrdinalIgnoreCase));

        var settings = context.AnalyzerConfigOptionsProvider.Select((options, _) => new ProjectSettings(
            Read(options.GlobalOptions, "RootNamespace"),
            Read(options.GlobalOptions, "ProjectDir"),
            string.Equals(Read(options.GlobalOptions, "DesignTimeBuild"), "true", StringComparison.OrdinalIgnoreCase)));

        var parseOptions = context.ParseOptionsProvider.Select((options, _) => (CSharpParseOptions)options);

        var ownComponents = files.Combine(parseOptions)
            .SelectMany((input, cancel) => Lowering.FindComponents(Text(input.Left, cancel), input.Right))
            .Collect();
        var components = ownComponents
            .Combine(context.CompilationProvider.Select((compilation, _) => LibraryComponents.Find(compilation)))
            .Select((both, _) => new ComponentIndex(both.Left).Concat(both.Right));

        var inputs = files.Combine(components).Combine(settings).Combine(parseOptions);
        context.RegisterSourceOutput(inputs, (output, input) =>
        {
            var (((file, index), project), options) = input;
            Generate(output, file, new(
                file.Path, DefaultNamespace(project, file.Path), index,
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
            output.ReportDiagnostic(Diagnostic.Create(Descriptor(error.Id), location, error.Message));
        }
        var hintName = RelativePath(project, file.Path).Replace('/', '.');
        output.AddSource(hintName + ".g.cs", SourceText.From(result.Code, Encoding.UTF8));
    }

    private static DiagnosticDescriptor Descriptor(string id) =>
        new(id, "CSX error", "{0}", "Csx", DiagnosticSeverity.Error, isEnabledByDefault: true);

    private static string Text(AdditionalText file, CancellationToken cancel) => file.GetText(cancel)?.ToString() ?? "";

    private static string Read(Microsoft.CodeAnalysis.Diagnostics.AnalyzerConfigOptions options, string property) =>
        options.TryGetValue("build_property." + property, out var value) ? value : "";

    /// <summary>With forward slashes. A file from outside the project, such as a linked one, counts as at its root.</summary>
    private static string RelativePath(ProjectSettings project, string path)
    {
        var directory = project.Directory.Replace('\\', '/').TrimEnd('/') + "/";
        path = path.Replace('\\', '/');
        return path.StartsWith(directory, StringComparison.OrdinalIgnoreCase)
            ? path.Substring(directory.Length)
            : path.Substring(path.LastIndexOf('/') + 1);
    }

    /// <summary>RootNamespace plus the folder path, as Razor does it.</summary>
    private static string DefaultNamespace(ProjectSettings project, string path)
    {
        var parts = RelativePath(project, path).Split('/');
        var folders = parts.Take(parts.Length - 1).Select(ToIdentifier);
        return string.Join(".", new[] { project.RootNamespace }.Concat(folders).Where(part => part != ""));
    }

    private static string ToIdentifier(string folder)
    {
        var name = new string(folder.Select(c => SyntaxFacts.IsIdentifierPartCharacter(c) ? c : '_').ToArray());
        return SyntaxFacts.IsIdentifierStartCharacter(name[0]) ? name : "_" + name;
    }
}
