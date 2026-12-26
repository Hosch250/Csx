using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Fibra.Analyzers;

/// <summary>Recognizes calls of the hooks in Fibra.State.</summary>
internal static class HookCall
{
    private static readonly HashSet<string> WithDeps = ["UseEffect", "UseLayoutEffect", "UseMemo", "UseCallback"];

    public static SimpleNameSyntax? NameOf(ExpressionSyntax expression) => expression switch
    {
        SimpleNameSyntax name => name,
        MemberAccessExpressionSyntax access => access.Name,
        _ => null,
    };

    /// <summary>The method when it's one of these hooks, or else null. Names are cheap to check, so that comes first.</summary>
    public static IMethodSymbol? Find(InvocationExpressionSyntax call, SemanticModel model, CancellationToken cancel, params string[] hooks) =>
        NameOf(call.Expression) is { } name && hooks.Contains(name.Identifier.ValueText)
        && model.GetSymbolInfo(call, cancel).Symbol is IMethodSymbol { ContainingType: { Name: "State", ContainingNamespace.Name: "Fibra" } } method ? method : null;

    /// <summary>What a call passes for a parameter, by name or by position. Null when it passes nothing.</summary>
    public static ExpressionSyntax? ArgumentFor(InvocationExpressionSyntax call, IMethodSymbol method, string parameter)
    {
        var position = method.Parameters.Select(p => p.Name).ToList().IndexOf(parameter);
        return call.ArgumentList.Arguments.Where((a, i) => a.NameColon is { } named ? named.Name.Identifier.ValueText == parameter : i == position).FirstOrDefault()?.Expression;
    }

    /// <summary>The hook that takes the function together with deps, such as UseEffect. Null when there's none.</summary>
    public static (string Hook, ExpressionSyntax Deps)? WithDepsOf(AnonymousFunctionExpressionSyntax function, SemanticModel model, CancellationToken cancel)
    {
        if (function.Parent is not ArgumentSyntax { Parent: ArgumentListSyntax { Arguments: [var first, { Expression: var deps }], Parent: InvocationExpressionSyntax call } }) return null;
        if (first.Expression != function || Find(call, model, cancel, [.. WithDeps]) is not { } hook) return null;
        return (hook.Name, deps);
    }

    /// <summary>The deps as text. Null when they can't be read, or when there's nothing to leave out (Deps.None).</summary>
    public static HashSet<string>? ListedIn(ExpressionSyntax deps) => deps switch
    {
        CollectionExpressionSyntax list when list.Elements.All(e => e is ExpressionElementSyntax) =>
            [.. list.Elements.Cast<ExpressionElementSyntax>().Select(e => WithoutTrivia(e.Expression))],
        MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Once" } => [],
        _ => null,
    };

    public static string WithoutTrivia(SyntaxNode node) => string.Concat(node.DescendantTokens().Select(t => t.Text));

    public static bool IsInFibra(ITypeSymbol? type, string name) => type is { ContainingNamespace: { Name: "Fibra", ContainingNamespace.IsGlobalNamespace: true } } && type.Name == name;
}
