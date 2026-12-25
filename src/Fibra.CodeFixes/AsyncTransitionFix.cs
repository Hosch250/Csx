using System.Collections.Immutable;
using System.Composition;
using Fibra.Analyzers;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace Fibra.CodeFixes;

/// <summary>CSX1304: turns "startTransition(async …)" into "startTransition.Async(async …)".</summary>
[ExportCodeFixProvider(LanguageNames.CSharp), Shared]
public sealed class AsyncTransitionFix : TextFixProvider
{
    public override ImmutableArray<string> FixableDiagnosticIds => ["CSX1304"];

    protected override TextFix? GetFix(SyntaxNode node, Diagnostic diagnostic, SemanticModel model, CancellationToken cancel) =>
        diagnostic.Properties.ContainsKey(AsyncTransitionAnalyzer.HasAsyncProperty) && node.FirstAncestorOrSelf<InvocationExpressionSyntax>() is { } call
            ? new("Wait for it with Async", new TextChange(new(call.Expression.Span.End, 0), ".Async")) : null;
}
