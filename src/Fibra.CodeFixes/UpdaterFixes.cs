using System.Collections.Immutable;
using System.Composition;
using Fibra.Analyzers;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace Fibra.CodeFixes;

/// <summary>CSX1303: turns "setCount(count + 1)" into an updater.</summary>
[ExportCodeFixProvider(LanguageNames.CSharp), Shared]
public sealed class UseUpdaterFix : TextFixProvider
{
    public override ImmutableArray<string> FixableDiagnosticIds => ["CSX1303"];

    protected override TextFix? GetFix(SyntaxNode node, Diagnostic diagnostic, SemanticModel model, CancellationToken cancel)
    {
        if (node.FirstAncestorOrSelf<InvocationExpressionSyntax>() is not { } call || StateSet.From(call, model, cancel) is not { } set) return null;
        // An updater can't wait.
        if (set.Value.DescendantNodesAndSelf().OfType<AwaitExpressionSyntax>().Any()) return null;
        if (FreeName(set.Call, model, set.State.Name.TrimStart('@').Substring(0, 1).ToLowerInvariant(), "previous", "latest") is not { } latest) return null;

        var changes = set.Reads(model, cancel).Select(read => new TextChange(read.Span, latest)).ToList();
        changes.Insert(0, new(new(set.Value.SpanStart, 0), $"{latest} => "));
        if (!IsLowered(node)) changes.Insert(0, new(new(call.Expression.Span.End, 0), ".Update"));
        return new("Set it from the latest value", [.. changes]);
    }
}

/// <summary>CS1660: an updater passed to a setter where the lowering doesn't rewrite it, such as one from a prop (spec 4.1).</summary>
[ExportCodeFixProvider(LanguageNames.CSharp), Shared]
public sealed class CallUpdateFix : TextFixProvider
{
    public override ImmutableArray<string> FixableDiagnosticIds => ["CS1660"];

    protected override TextFix? GetFix(SyntaxNode node, Diagnostic diagnostic, SemanticModel model, CancellationToken cancel) =>
        SetterCalledWith(node, model, cancel) is { } setter ? new("Call Update", new TextChange(new(setter.Span.End, 0), ".Update")) : null;

    /// <summary>What's called, when the node is in a lambda that is passed to a Setter.</summary>
    public static ExpressionSyntax? SetterCalledWith(SyntaxNode node, SemanticModel model, CancellationToken cancel) =>
        node.FirstAncestorOrSelf<AnonymousFunctionExpressionSyntax>()?.Parent is ArgumentSyntax { Parent: ArgumentListSyntax { Arguments.Count: 1, Parent: InvocationExpressionSyntax call } }
        && HookCall.IsInFibra(model.GetTypeInfo(call.Expression, cancel).Type, "Setter") ? call.Expression : null;
}
