using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Fibra.Analyzers;

/// <summary>Finds state that is set from an old value, and updaters that wait (spec 4.1).</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class SetterAnalyzer : DiagnosticAnalyzer
{
    private static readonly DiagnosticDescriptor AsyncUpdater = new(
        "CSX1302", "Async updater", "An updater can't be async. Wait first, and then call '{0}' with the result.",
        "Fibra.State", DiagnosticSeverity.Error, isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor Stale = new(
        "CSX1303", "State set from an old value", "'{0}' can be out of date here, because {1}. Pass a function to '{2}', which gets the latest value.",
        "Fibra.State", DiagnosticSeverity.Warning, isEnabledByDefault: true);

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => [AsyncUpdater, Stale];

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.Analyze | GeneratedCodeAnalysisFlags.ReportDiagnostics);
        context.RegisterSyntaxNodeAction(AnalyzeCall, SyntaxKind.InvocationExpression);
    }

    private static void AnalyzeCall(SyntaxNodeAnalysisContext context)
    {
        var call = (InvocationExpressionSyntax)context.Node;
        var (model, cancel) = (context.SemanticModel, context.CancellationToken);
        if (UpdatedSetter(call, model, cancel) is { } setter)
        {
            if (call.ArgumentList.Arguments is [{ Expression: AnonymousFunctionExpressionSyntax { AsyncKeyword: { RawKind: not 0 } keyword } }])
                context.ReportDiagnostic(Diagnostic.Create(AsyncUpdater, keyword.GetLocation(), setter));
        }
        else if (StateSet.From(call, model, cancel) is { } set && set.Reads(model, cancel).Any() && WhyStale(set, model, cancel) is { } reason)
            context.ReportDiagnostic(Diagnostic.Create(Stale, call.GetLocation(), set.State.Name, reason, set.Setter.Name));
    }

    /// <summary>"setCount" for "setCount.Update(…)". By type, because the call doesn't bind when the updater is wrong.</summary>
    private static string? UpdatedSetter(InvocationExpressionSyntax call, SemanticModel model, CancellationToken cancel) =>
        call.Expression is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Update", Expression: var setter }
        && HookCall.IsInFibra(model.GetTypeInfo(setter, cancel).Type, "Setter") ? setter.ToString() : null;

    private static string? WhyStale(StateSet set, SemanticModel model, CancellationToken cancel)
    {
        if (CodeOrder.StatementsBefore(set.Call).Any(s => Sets(s, set.Setter, model, cancel))) return $"'{set.Setter.Name}' was called before in this block";
        if (CodeOrder.IsAfterAwait(set.Call, model)) return "this runs after an 'await'";
        foreach (var function in set.Call.Ancestors().OfType<AnonymousFunctionExpressionSyntax>())
            if (HookCall.WithDepsOf(function, model, cancel) is var (hook, deps) && HookCall.ListedIn(deps) is { } listed && !listed.Contains(set.State.Name))
                return $"the deps of '{hook}' leave it out";
        return null;
    }

    private static bool Sets(StatementSyntax statement, ILocalSymbol setter, SemanticModel model, CancellationToken cancel)
    {
        if (statement is not ExpressionStatementSyntax { Expression: InvocationExpressionSyntax { Expression: var called } }) return false;
        if (called is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Update" } update) called = update.Expression;
        return called is IdentifierNameSyntax && SymbolEqualityComparer.Default.Equals(StateSet.SetterOf(called, model, cancel), setter);
    }
}
