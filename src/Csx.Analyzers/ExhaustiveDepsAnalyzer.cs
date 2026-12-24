using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Csx.Analyzers;

/// <summary>Finds values that an effect or memoized function reads but its deps leave out (spec 4.3).</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ExhaustiveDepsAnalyzer : DiagnosticAnalyzer
{
    private static readonly DiagnosticDescriptor Missing = new(
        "CSX1003", "Missing dependency", "The deps of '{0}' leave out '{1}', so it can use an old value. Add it to the list.",
        "Csx.Hooks", DiagnosticSeverity.Warning, isEnabledByDefault: true);

    private static readonly HashSet<string> Hooks = ["UseEffect", "UseLayoutEffect", "UseMemo", "UseCallback"];

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => [Missing];

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.Analyze | GeneratedCodeAnalysisFlags.ReportDiagnostics);
        context.RegisterSyntaxNodeAction(AnalyzeCall, SyntaxKind.InvocationExpression);
    }

    private static void AnalyzeCall(SyntaxNodeAnalysisContext context)
    {
        var call = (InvocationExpressionSyntax)context.Node;
        if (call.ArgumentList.Arguments is not [{ Expression: AnonymousFunctionExpressionSyntax function }, { Expression: var deps }]) return;
        var name = (call.Expression is MemberAccessExpressionSyntax access ? access.Name : call.Expression as SimpleNameSyntax)?.Identifier.ValueText;
        if (name is null || !Hooks.Contains(name)) return;
        if (context.SemanticModel.GetSymbolInfo(call, context.CancellationToken).Symbol?.ContainingType is not { Name: "State", ContainingNamespace.Name: "Csx" }) return;
        if (ListedIn(deps) is not { } listed) return;

        var reported = new HashSet<string>();
        foreach (var identifier in function.DescendantNodes().OfType<IdentifierNameSyntax>())
        {
            if (context.SemanticModel.GetSymbolInfo(identifier, context.CancellationToken).Symbol is not { } symbol) continue;
            if (!IsReactive(symbol, function) || IsStable(symbol, context)) continue;
            // "user.Name" is covered by "user" and by "user.Name", but not by "user.Id".
            if (PathsFrom(identifier).Any(listed.Contains) || !reported.Add(symbol.Name)) continue;
            context.ReportDiagnostic(Diagnostic.Create(Missing, deps.GetLocation(), name, symbol.Name));
        }
    }

    /// <summary>The deps as text. Null when they can't be read, or when there's nothing to leave out (Deps.None).</summary>
    private static HashSet<string>? ListedIn(ExpressionSyntax deps) => deps switch
    {
        CollectionExpressionSyntax list when list.Elements.All(e => e is ExpressionElementSyntax) =>
            new(list.Elements.Cast<ExpressionElementSyntax>().Select(e => WithoutTrivia(e.Expression))),
        MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Once" } => [],
        _ => null,
    };

    /// <summary>A parameter or local of the component, not of the function itself.</summary>
    private static bool IsReactive(ISymbol symbol, AnonymousFunctionExpressionSyntax function) =>
        symbol is IParameterSymbol or ILocalSymbol { IsConst: false }
        && symbol.DeclaringSyntaxReferences.All(r => !function.FullSpan.Contains(r.Span));

    /// <summary>What hooks return the same on every render: setters, dispatchers and refs.</summary>
    private static bool IsStable(ISymbol symbol, SyntaxNodeAnalysisContext context)
    {
        if (symbol is not ILocalSymbol local) return false;
        if (local.Type is { Name: "Setter" or "Ref", ContainingNamespace.Name: "Csx" }) return true;
        // var (state, dispatch) = UseReducer(…)
        var declaration = local.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax(context.CancellationToken);
        return declaration is SingleVariableDesignationSyntax { Parent: ParenthesizedVariableDesignationSyntax { Variables: [_, var second] } }
            && second == declaration && declaration.FirstAncestorOrSelf<AssignmentExpressionSyntax>()?.Right is InvocationExpressionSyntax { Expression: var hook }
            && hook.ToString().Split('.').Last().StartsWith("UseReducer", StringComparison.Ordinal);
    }

    /// <summary>"user", "user.Address", "user.Address.City": the use of a variable, and every value on the way to it.</summary>
    private static IEnumerable<string> PathsFrom(ExpressionSyntax expression)
    {
        yield return WithoutTrivia(expression);
        while (expression.Parent is MemberAccessExpressionSyntax parent && parent.Expression == expression)
        {
            expression = parent;
            yield return WithoutTrivia(expression);
        }
    }

    private static string WithoutTrivia(SyntaxNode node) => string.Concat(node.DescendantTokens().Select(t => t.Text));
}
