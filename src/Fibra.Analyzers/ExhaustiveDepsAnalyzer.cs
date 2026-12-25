using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Fibra.Analyzers;

/// <summary>Finds values that an effect or memoized function reads but its deps leave out (spec 4.3).</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ExhaustiveDepsAnalyzer : DiagnosticAnalyzer
{
    private static readonly DiagnosticDescriptor Missing = new(
        "CSX1003", "Missing dependency", "The deps of '{0}' leave out '{1}', so it can use an old value. Add it to the list.",
        "Fibra.Hooks", DiagnosticSeverity.Warning, isEnabledByDefault: true);

    /// <summary>For the code fix: what to add to the list.</summary>
    internal const string NameProperty = "Name";

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => [Missing];

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.Analyze | GeneratedCodeAnalysisFlags.ReportDiagnostics);
        // Not of the function alone: when an editor checks one file, Roslyn drops what is reported outside the analyzed node.
        context.RegisterSyntaxNodeAction(AnalyzeCall, SyntaxKind.InvocationExpression);
    }

    private static void AnalyzeCall(SyntaxNodeAnalysisContext context)
    {
        if (((InvocationExpressionSyntax)context.Node).ArgumentList.Arguments is not [{ Expression: AnonymousFunctionExpressionSyntax function }, _]) return;
        if (HookCall.WithDepsOf(function, context.SemanticModel, context.CancellationToken) is not var (name, deps)) return;
        if (HookCall.ListedIn(deps) is not { } listed) return;

        var reported = new HashSet<string>();
        foreach (var identifier in function.DescendantNodes().OfType<IdentifierNameSyntax>())
        {
            // The name of an argument, as in "Move(x: 1)", is a parameter of the called method. Props in markup lower to these.
            if (identifier.Parent is NameColonSyntax) continue;
            if (context.SemanticModel.GetSymbolInfo(identifier, context.CancellationToken).Symbol is not { } symbol) continue;
            if (!IsReactive(symbol, function) || IsStable(symbol, context)) continue;
            // "user.Name" is covered by "user" and by "user.Name", but not by "user.Id".
            if (PathsFrom(identifier).Any(listed.Contains) || reported.Contains(symbol.Name)) continue;
            // That's CSX1303, which has a better way out than a longer list.
            if (StateSet.IsReadForItself(identifier, symbol, context.SemanticModel, context.CancellationToken)) continue;
            reported.Add(symbol.Name);
            var properties = ImmutableDictionary<string, string?>.Empty.Add(NameProperty, identifier.Identifier.Text);
            context.ReportDiagnostic(Diagnostic.Create(Missing, deps.GetLocation(), properties, name, symbol.Name));
        }
    }

    /// <summary>A parameter or local of the component, not of the function itself.</summary>
    private static bool IsReactive(ISymbol symbol, AnonymousFunctionExpressionSyntax function) =>
        symbol is IParameterSymbol or ILocalSymbol { IsConst: false }
        && symbol.DeclaringSyntaxReferences.All(r => !function.FullSpan.Contains(r.Span));

    /// <summary>What hooks return the same on every render: setters, dispatchers, refs, startTransition and effect events.</summary>
    private static bool IsStable(ISymbol symbol, SyntaxNodeAnalysisContext context)
    {
        if (symbol is not ILocalSymbol local) return false;
        if (local.Type is { Name: "Setter" or "Ref" or "TransitionStarter", ContainingNamespace.Name: "Fibra" }) return true;
        // var onTick = UseEffectEvent(…)
        var declaration = local.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax(context.CancellationToken);
        if (declaration is VariableDeclaratorSyntax { Initializer.Value: InvocationExpressionSyntax value }) return HookCall.NameOf(value.Expression)?.Identifier.ValueText == "UseEffectEvent";
        // var (state, dispatch) = UseReducer(…)
        return declaration is SingleVariableDesignationSyntax { Parent: ParenthesizedVariableDesignationSyntax { Variables: [_, var second, ..] } }
            && second == declaration && declaration.FirstAncestorOrSelf<AssignmentExpressionSyntax>()?.Right is InvocationExpressionSyntax { Expression: var hook }
            && HookCall.NameOf(hook)?.Identifier.ValueText is "UseReducer" or "UseActionState" or "UseOptimistic";
    }

    /// <summary>"user", "user.Address", "user.Address.City": the use of a variable, and every value on the way to it.</summary>
    private static IEnumerable<string> PathsFrom(ExpressionSyntax expression)
    {
        yield return HookCall.WithoutTrivia(expression);
        while (expression.Parent is MemberAccessExpressionSyntax parent && parent.Expression == expression)
        {
            expression = parent;
            yield return HookCall.WithoutTrivia(expression);
        }
    }
}
