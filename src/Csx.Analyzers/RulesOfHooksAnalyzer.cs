using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Csx.Analyzers;

/// <summary>Hooks must run in the same order on every render (spec 4.3).</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class RulesOfHooksAnalyzer : DiagnosticAnalyzer
{
    private static readonly DiagnosticDescriptor Conditional = new(
        "CSX1001", "Hook might not run on every render", "'{0}' is called {1}. Hooks must run in the same order on every render.",
        "Csx.Hooks", DiagnosticSeverity.Error, isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor Outside = new(
        "CSX1002", "Hook called outside a component", "'{0}' can only be called from a component or from another hook",
        "Csx.Hooks", DiagnosticSeverity.Error, isEnabledByDefault: true);

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => [Conditional, Outside];

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        // Components are generated code.
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.Analyze | GeneratedCodeAnalysisFlags.ReportDiagnostics);
        context.RegisterSyntaxNodeAction(AnalyzeCall, SyntaxKind.InvocationExpression);
    }

    private static void AnalyzeCall(SyntaxNodeAnalysisContext context)
    {
        var call = (InvocationExpressionSyntax)context.Node;
        // Names are cheap to check, so do it before asking for the symbol.
        if (NameOf(call.Expression) is not { } name || !IsHookName(name.Identifier.ValueText)) return;
        if (context.SemanticModel.GetSymbolInfo(call, context.CancellationToken).Symbol is not IMethodSymbol method || !IsHook(method)) return;

        var descriptor = Outside;
        var place = "";
        if (IsComponentOrHook(call, context))
        {
            if (HookPlacement.Problem(call) is not { } problem) return;
            (descriptor, place) = (Conditional, problem);
        }
        context.ReportDiagnostic(Diagnostic.Create(descriptor, name.GetLocation(), method.Name, place));
    }

    private static SimpleNameSyntax? NameOf(ExpressionSyntax expression) => expression switch
    {
        SimpleNameSyntax name => name,
        MemberAccessExpressionSyntax access => access.Name,
        _ => null,
    };

    /// <summary>"UseState", or exactly "Use" for contexts.</summary>
    private static bool IsHookName(string name) =>
        name.StartsWith("Use", StringComparison.Ordinal) && (name.Length == 3 || char.IsUpper(name[3]));

    /// <summary>Excludes builder APIs such as UseRouting, which are extension methods or don't know about CSX.</summary>
    private static bool IsHook(IMethodSymbol method) =>
        IsHookName(method.Name) && method.MethodKind == MethodKind.Ordinary
        && method is { IsStatic: true, IsExtensionMethod: false, ContainingType.IsExtension: false }
        && (method.ContainingAssembly.Name == "Csx.Core"
            || method.ContainingAssembly.Modules.Any(m => m.ReferencedAssemblies.Any(a => a.Name == "Csx.Core")));

    private static bool IsComponentOrHook(SyntaxNode call, SyntaxNodeAnalysisContext context)
    {
        if (call.FirstAncestorOrSelf<MemberDeclarationSyntax>() is not MethodDeclarationSyntax declaration) return false;
        if (context.SemanticModel.GetDeclaredSymbol(declaration, context.CancellationToken) is not { } method) return false;
        return IsHook(method) || IsComponentBody(method);
    }

    /// <summary>The method that a component's body is generated into, or Render in a component written by hand.</summary>
    private static bool IsComponentBody(IMethodSymbol method) =>
        method.Name is "Body" or "Render" && method.IsStatic
        && method.ContainingType.AllInterfaces.Any(i => i is { Name: "IComponent", ContainingNamespace.Name: "Csx" });
}
