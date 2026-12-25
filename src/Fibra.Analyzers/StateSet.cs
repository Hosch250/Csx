using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Fibra.Analyzers;

/// <summary>A call "setCount(value)" for "var (count, setCount) = UseState(…)".</summary>
/// <param name="State">The variable with the value from the last render: "count".</param>
internal sealed record StateSet(InvocationExpressionSyntax Call, ILocalSymbol Setter, ILocalSymbol State)
{
    public ExpressionSyntax Value => Call.ArgumentList.Arguments[0].Expression;

    /// <summary>Null when the call isn't one, or when it passes an updater.</summary>
    public static StateSet? From(InvocationExpressionSyntax call, SemanticModel model, CancellationToken cancel)
    {
        if (call is not { Expression: IdentifierNameSyntax name, ArgumentList.Arguments: [{ Expression: not AnonymousFunctionExpressionSyntax }] }) return null;
        if (SetterOf(name, model, cancel) is not { } setter) return null;
        var declaration = setter.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax(cancel);
        if (declaration is not SingleVariableDesignationSyntax { Parent: ParenthesizedVariableDesignationSyntax { Variables: [SingleVariableDesignationSyntax first, var second] } } || second != declaration) return null;
        if (declaration.FirstAncestorOrSelf<AssignmentExpressionSyntax>()?.Right is not InvocationExpressionSyntax hook || HookCall.NameOf(hook.Expression)?.Identifier.ValueText != "UseState") return null;
        return model.GetDeclaredSymbol(first, cancel) is ILocalSymbol state ? new(call, setter, state) : null;
    }

    /// <summary>The setter that a name stands for, or null.</summary>
    public static ILocalSymbol? SetterOf(ExpressionSyntax name, SemanticModel model, CancellationToken cancel) =>
        model.GetSymbolInfo(name, cancel).Symbol is ILocalSymbol local && HookCall.IsInFibra(local.Type, "Setter") ? local : null;

    /// <summary>Where the value uses the state that the call sets.</summary>
    public IEnumerable<IdentifierNameSyntax> Reads(SemanticModel model, CancellationToken cancel) => Value.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>()
        .Where(n => n.Identifier.ValueText == State.Name && SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(n, cancel).Symbol, State));

    /// <summary>Whether the name is only read to compute the next value of the same state, which an updater does better.</summary>
    public static bool IsReadForItself(IdentifierNameSyntax name, ISymbol symbol, SemanticModel model, CancellationToken cancel) => name.Ancestors()
        .TakeWhile(node => node is not StatementSyntax).OfType<InvocationExpressionSyntax>()
        .Any(call => From(call, model, cancel) is { } set && set.Value.Span.Contains(name.Span) && SymbolEqualityComparer.Default.Equals(set.State, symbol));
}
