using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Fibra.Analyzers;

/// <summary>Finds async functions passed to a transition that doesn't wait for them (spec 4.6).</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class AsyncTransitionAnalyzer : DiagnosticAnalyzer
{
    private static readonly DiagnosticDescriptor NotAwaited = new(
        "CSX1304", "Async transition", "Nothing waits for this function, so the transition ends early and exceptions in it are lost. Use the function from UseTransition, as in 'startTransition.Async(async () => …)'.",
        "Fibra.State", DiagnosticSeverity.Error, isEnabledByDefault: true);

    /// <summary>For the code fix: set when adding ".Async" is enough.</summary>
    internal const string HasAsyncProperty = "HasAsync";

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => [NotAwaited];

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.Analyze | GeneratedCodeAnalysisFlags.ReportDiagnostics);
        context.RegisterSyntaxNodeAction(AnalyzeCall, SyntaxKind.InvocationExpression);
    }

    private static void AnalyzeCall(SyntaxNodeAnalysisContext context)
    {
        var call = (InvocationExpressionSyntax)context.Node;
        if (call.ArgumentList.Arguments is not [{ Expression: AnonymousFunctionExpressionSyntax { AsyncKeyword: { RawKind: not 0 } keyword } }]) return;
        var isStarter = HookCall.IsInFibra(context.SemanticModel.GetTypeInfo(call.Expression, context.CancellationToken).Type, "TransitionStarter");
        if (!isStarter && HookCall.Find(call, context.SemanticModel, context.CancellationToken, "StartTransition") is null) return;
        var properties = isStarter ? ImmutableDictionary<string, string?>.Empty.Add(HasAsyncProperty, "") : null;
        context.ReportDiagnostic(Diagnostic.Create(NotAwaited, keyword.GetLocation(), properties));
    }
}
