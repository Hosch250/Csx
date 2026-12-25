using System.Collections.Immutable;
using System.Composition;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace Fibra.CodeFixes;

/// <summary>CSX1004: gives an async effect the token as a parameter.</summary>
[ExportCodeFixProvider(LanguageNames.CSharp), Shared]
public sealed class TakeTokenFix : TextFixProvider
{
    public override ImmutableArray<string> FixableDiagnosticIds => ["CSX1004"];

    protected override TextFix? GetFix(SyntaxNode node, Diagnostic diagnostic, SemanticModel model, CancellationToken cancel) =>
        node.FirstAncestorOrSelf<InvocationExpressionSyntax>()?.ArgumentList.Arguments.FirstOrDefault()?.Expression is ParenthesizedLambdaExpressionSyntax { ParameterList: var parameters } effect
        && FreeName(effect, model, "cancel", "token") is { } name ? new("Take the cancellation token", new TextChange(parameters.Span, name)) : null;
}
