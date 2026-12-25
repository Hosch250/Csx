using Csx.Compiler;
using Csx.LanguageServer.Protocol;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;
using Diagnostic = Csx.LanguageServer.Protocol.Diagnostic;
using DiagnosticSeverity = Csx.LanguageServer.Protocol.DiagnosticSeverity;
using RoslynSeverity = Microsoft.CodeAnalysis.DiagnosticSeverity;

namespace Csx.LanguageServer;

/// <summary>The errors and warnings that a build would report in a file.</summary>
internal static class Diagnostics
{
    public static async Task<List<Diagnostic>> GetAsync(Snapshot snapshot, CsxFile file, CancellationToken cancel)
    {
        var found = file.Lowered.Diagnostics
            .Select(d => Create(file, d.Span, d.IsWarning ? DiagnosticSeverity.Warning : DiagnosticSeverity.Error, d.Id, d.Message)).ToList();

        // As in a build, a component with a syntax error gets no other errors.
        var isValid = found.All(d => d.Severity != DiagnosticSeverity.Error);
        var checkedFile = isValid ? file : file.WithText(file.Text, snapshot.ProjectOf(file).OptionsFor(file.Path, Bodies.Valid));
        var document = isValid ? snapshot.DocumentOf(file) : snapshot.DocumentWith(checkedFile);
        foreach (var error in await GetSemanticAsync(document, cancel))
            if (Convert(checkedFile, error) is { } converted) found.Add(converted);
        return found.Distinct().OrderBy(d => d.Range.Start.Line).ThenBy(d => d.Range.Start.Character).ToList();
    }

    private static async Task<IEnumerable<Microsoft.CodeAnalysis.Diagnostic>> GetSemanticAsync(Document document, CancellationToken cancel)
    {
        var model = await document.GetSemanticModelAsync(cancel);
        if (model is null) return [];
        // The lowering has reported the syntax errors already.
        var fromCompiler = model.GetDeclarationDiagnostics(cancellationToken: cancel).Concat(model.GetMethodBodyDiagnostics(cancellationToken: cancel));

        var options = new CompilationWithAnalyzersOptions(document.Project.AnalyzerOptions, onAnalyzerException: null, concurrentAnalysis: true, logAnalyzerExecutionTime: false);
        var fromAnalyzers = await model.Compilation.WithAnalyzers(CsxTooling.Analyzers, options).GetAnalyzerSemanticDiagnosticsAsync(model, null, cancel);
        return fromCompiler.Concat(fromAnalyzers).Where(d => !d.IsSuppressed && d.Severity >= RoslynSeverity.Warning);
    }

    /// <summary>Null for a warning about code that isn't in the .csxm file.</summary>
    private static Diagnostic? Convert(CsxFile file, Microsoft.CodeAnalysis.Diagnostic diagnostic)
    {
        var span = diagnostic.Location.SourceSpan;
        var isError = diagnostic.Severity == RoslynSeverity.Error;
        var isMapped = file.Code.Segments.Any(s => s.Kind != MappingKind.NameCopy && s.Span.IntersectsWith(span));
        if (!isError && !isMapped) return null;
        return Create(file, file.Code.ToSource(span), isError ? DiagnosticSeverity.Error : DiagnosticSeverity.Warning,
            diagnostic.Id, DiagnosticWording.For(diagnostic, file));
    }

    private static Diagnostic Create(CsxFile file, TextSpan span, DiagnosticSeverity severity, string id, string message) =>
        new(file.Text.ToRange(span), severity, id, id.StartsWith("CSX", StringComparison.Ordinal) ? "csx" : "csharp", message);
}
