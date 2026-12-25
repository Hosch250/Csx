using System.Collections.Immutable;
using System.Composition;
using Fibra.Analyzers;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace Fibra.CodeFixes;

/// <summary>CSX1003: adds what's missing to the deps.</summary>
[ExportCodeFixProvider(LanguageNames.CSharp), Shared]
public sealed class AddDependencyFix : TextFixProvider
{
    public override ImmutableArray<string> FixableDiagnosticIds => ["CSX1003"];

    protected override TextFix? GetFix(SyntaxNode node, Diagnostic diagnostic, SemanticModel model, CancellationToken cancel)
    {
        if (!diagnostic.Properties.TryGetValue(ExhaustiveDepsAnalyzer.NameProperty, out var name)) return null;
        var change = node.FirstAncestorOrSelf<ExpressionSyntax>(n => n.Span == diagnostic.Location.SourceSpan) switch
        {
            CollectionExpressionSyntax { Elements: [.., var last] } => new TextChange(new(last.Span.End, 0), $", {name}"),
            { } deps => new TextChange(deps.Span, $"[{name}]"),
            _ => default(TextChange?),
        };
        return change is { } found ? new($"Add '{name}' to the deps", found) : null;
    }
}
