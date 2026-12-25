using System.Collections.Immutable;
using System.Composition;
using Fibra.Analyzers;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace Fibra.CodeFixes;

/// <summary>CSX1301: changes the type argument in "UseState&lt;List&lt;int&gt;&gt;([])". Other forms are up to the user.</summary>
[ExportCodeFixProvider(LanguageNames.CSharp), Shared]
public sealed class ImmutableStateFix : TextFixProvider
{
    public override ImmutableArray<string> FixableDiagnosticIds => ["CSX1301"];

    protected override TextFix? GetFix(SyntaxNode node, Diagnostic diagnostic, SemanticModel model, CancellationToken cancel)
    {
        if (node.FirstAncestorOrSelf<GenericNameSyntax>(n => n.Span == diagnostic.Location.SourceSpan) is not { TypeArgumentList.Arguments: [var type, ..] }) return null;
        if (model.GetTypeInfo(type, cancel).Type is not { } state || MutableStateAnalyzer.ImmutableNameFor(state) is not { } better) return null;
        // A comparer for the old type wouldn't fit the new one.
        if (node.FirstAncestorOrSelf<InvocationExpressionSyntax>() is { } call && model.GetSymbolInfo(call, cancel).Symbol is IMethodSymbol hook
            && HookCall.ArgumentFor(call, hook, "comparer") is { } comparer && !comparer.IsKind(SyntaxKind.NullLiteralExpression)) return null;
        if (type is NullableTypeSyntax nullable) type = nullable.ElementType;
        var change = type switch
        {
            ArrayTypeSyntax { RankSpecifiers: [{ Rank: 1 }] } array => new TextChange(array.Span, $"{better}<{array.ElementType}>"),
            QualifiedNameSyntax { Right: GenericNameSyntax generic } name => new TextChange(name.Span, better + generic.TypeArgumentList),
            GenericNameSyntax generic => new TextChange(generic.Identifier.Span, better),
            _ => default(TextChange?),
        };
        if (change is not { } found) return null;
        var isKnown = model.LookupNamespacesAndTypes(node.SpanStart, name: better).Any();
        return new($"Use {better}", found) { Import = isKnown ? null : "System.Collections.Immutable" };
    }
}
