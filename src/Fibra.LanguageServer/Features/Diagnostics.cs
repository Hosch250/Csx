using Fibra.Compiler;
using Fibra.LanguageServer.Protocol;
using Fibra.LanguageServer.Workspaces;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;
using Diagnostic = Fibra.LanguageServer.Protocol.Diagnostic;
using DiagnosticSeverity = Fibra.LanguageServer.Protocol.DiagnosticSeverity;
using RoslynDiagnostic = Microsoft.CodeAnalysis.Diagnostic;
using RoslynSeverity = Microsoft.CodeAnalysis.DiagnosticSeverity;

namespace Fibra.LanguageServer.Features;

/// <summary>An error or warning, as the editor shows it and as it was found: by the lowering or by Roslyn.</summary>
internal sealed record Problem(Diagnostic Shown, CsxDiagnostic? FromLowering = null, RoslynDiagnostic? FromRoslyn = null);

/// <param name="File">As a build sees it. Its text is the editor's.</param>
/// <param name="Model">Of the document for that file.</param>
internal sealed record CheckedFile(CsxFile File, Document Document, SemanticModel Model, IReadOnlyList<Problem> Problems);

/// <summary>The errors and warnings that a build would report in a file.</summary>
internal static class Diagnostics
{
    public static async Task<List<Diagnostic>> GetAsync(Snapshot snapshot, CsxFile file, CancellationToken cancel) =>
        [.. (await CheckAsync(snapshot, file, cancel)).Problems.Select(p => p.Shown).Distinct()
            .OrderBy(d => d.Range.Start.Line).ThenBy(d => d.Range.Start.Character)];

    public static async Task<CheckedFile> CheckAsync(Snapshot snapshot, CsxFile file, CancellationToken cancel)
    {
        (file, var document) = await BuildView.GetAsync(snapshot, file, cancel);
        var model = (await document.GetSemanticModelAsync(cancel))!;
        var problems = file.Lowered.Diagnostics.Select(d => new Problem(
            Create(file, d.Span, d.IsWarning ? DiagnosticSeverity.Warning : DiagnosticSeverity.Error, d.Id, d.Message), FromLowering: d)).ToList();
        foreach (var found in await GetSemanticAsync(document, model, cancel))
            if (Convert(file, found, model, cancel) is { } shown) problems.Add(new(shown, FromRoslyn: found));
        return new(file, document, model, problems);
    }

    private static async Task<IEnumerable<RoslynDiagnostic>> GetSemanticAsync(Document document, SemanticModel model, CancellationToken cancel)
    {
        // The lowering has reported the syntax errors already.
        var fromCompiler = model.GetDeclarationDiagnostics(cancellationToken: cancel).Concat(model.GetMethodBodyDiagnostics(cancellationToken: cancel));

        var options = new CompilationWithAnalyzersOptions(document.Project.AnalyzerOptions, onAnalyzerException: null, concurrentAnalysis: true, logAnalyzerExecutionTime: false);
        var fromAnalyzers = await model.Compilation.WithAnalyzers(FibraTooling.Analyzers, options).GetAnalyzerSemanticDiagnosticsAsync(model, null, cancel);
        return fromCompiler.Concat(fromAnalyzers).Where(d => !d.IsSuppressed && (d.Severity >= RoslynSeverity.Warning || (d.Severity == RoslynSeverity.Info && IsCsx(d.Id))));
    }

    /// <summary>Null for a warning about code that isn't in the .csxm file.</summary>
    private static Diagnostic? Convert(CsxFile file, RoslynDiagnostic diagnostic, SemanticModel model, CancellationToken cancel)
    {
        var span = diagnostic.Location.SourceSpan;
        var isMapped = file.Code.Segments.Any(s => s.Kind != MappingKind.NameCopy && s.Span.IntersectsWith(span));
        if (diagnostic.Severity != RoslynSeverity.Error && !isMapped) return null;
        var severity = diagnostic.Severity switch
        {
            RoslynSeverity.Error => DiagnosticSeverity.Error,
            RoslynSeverity.Warning => DiagnosticSeverity.Warning,
            _ => DiagnosticSeverity.Information,
        };
        return Create(file, file.Code.ToSource(span), severity, diagnostic.Id, DiagnosticWording.For(diagnostic, file, model, cancel));
    }

    private static Diagnostic Create(CsxFile file, TextSpan span, DiagnosticSeverity severity, string id, string message) =>
        new(file.Text.ToRange(span), severity, id, IsCsx(id) ? "csx" : "csharp", message);

    private static bool IsCsx(string id) => id.StartsWith("CSX", StringComparison.Ordinal);
}
