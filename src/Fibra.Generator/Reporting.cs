using Fibra.Compiler;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace Fibra.Generator;

internal static class Reporting
{
    /// <summary>Reports what's wrong in a file that isn't C#.</summary>
    public static void Report(this SourceProductionContext output, IEnumerable<CsxDiagnostic> diagnostics, string path, SourceText source)
    {
        foreach (var diagnostic in diagnostics)
        {
            var location = Location.Create(path, diagnostic.Span, source.Lines.GetLinePositionSpan(diagnostic.Span));
            output.ReportDiagnostic(Diagnostic.Create(Descriptor(diagnostic), location, diagnostic.Message));
        }
    }

    private static DiagnosticDescriptor Descriptor(CsxDiagnostic diagnostic) => new(
        diagnostic.Id, "CSX", "{0}", "Fibra", diagnostic.IsWarning ? DiagnosticSeverity.Warning : DiagnosticSeverity.Error, isEnabledByDefault: true);
}
