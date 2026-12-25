using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Fibra.Analyzers;

/// <summary>Suggests the token to async effects that don't take it (spec 4.1).</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class AsyncEffectAnalyzer : DiagnosticAnalyzer
{
    private static readonly DiagnosticDescriptor NoToken = new(
        "CSX1004", "Async effect without a token", "This effect goes on after its deps change or the component goes away. With a parameter, as in 'async cancel => …', it gets a token that is cancelled then.",
        "Fibra.Hooks", DiagnosticSeverity.Info, isEnabledByDefault: true);

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => [NoToken];

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.Analyze | GeneratedCodeAnalysisFlags.ReportDiagnostics);
        context.RegisterSyntaxNodeAction(AnalyzeCall, SyntaxKind.InvocationExpression);
    }

    private static void AnalyzeCall(SyntaxNodeAnalysisContext context)
    {
        var call = (InvocationExpressionSyntax)context.Node;
        if (HookCall.Find(call, context.SemanticModel, context.CancellationToken, "UseEffect", "UseLayoutEffect") is not { Parameters: [{ Type: INamedTypeSymbol effect }, ..] }) return;
        if (effect is { Name: "Func", TypeArguments: [{ Name: "Task" }] })
            context.ReportDiagnostic(Diagnostic.Create(NoToken, HookCall.NameOf(call.Expression)!.GetLocation()));
    }
}
