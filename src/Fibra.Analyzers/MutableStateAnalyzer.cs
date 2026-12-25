using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Fibra.Analyzers;

/// <summary>Finds state in a collection that can change without a render (spec 4.2).</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class MutableStateAnalyzer : DiagnosticAnalyzer
{
    private static readonly DiagnosticDescriptor Mutable = new(
        "CSX1301", "State of a mutable collection type", "A change in a '{0}' doesn't render the component again. Use an '{1}', and set a new one for each change.",
        "Fibra.State", DiagnosticSeverity.Warning, isEnabledByDefault: true);

    private static readonly Dictionary<string, string> Immutable = new()
    {
        ["List"] = "ImmutableList", ["IList"] = "ImmutableList", ["ICollection"] = "ImmutableList", ["LinkedList"] = "ImmutableList",
        ["Collection"] = "ImmutableList", ["ObservableCollection"] = "ImmutableList",
        ["Dictionary"] = "ImmutableDictionary", ["IDictionary"] = "ImmutableDictionary",
        ["SortedDictionary"] = "ImmutableSortedDictionary", ["SortedList"] = "ImmutableSortedDictionary",
        ["HashSet"] = "ImmutableHashSet", ["ISet"] = "ImmutableHashSet", ["SortedSet"] = "ImmutableSortedSet",
        ["Queue"] = "ImmutableQueue", ["Stack"] = "ImmutableStack",
    };

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => [Mutable];

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.Analyze | GeneratedCodeAnalysisFlags.ReportDiagnostics);
        context.RegisterSyntaxNodeAction(AnalyzeCall, SyntaxKind.InvocationExpression);
    }

    private static void AnalyzeCall(SyntaxNodeAnalysisContext context)
    {
        var call = (InvocationExpressionSyntax)context.Node;
        if (HookCall.Find(call, context.SemanticModel, context.CancellationToken, "UseState", "UseReducer") is not { TypeArguments: [var state, ..] } hook) return;
        if (ImmutableNameFor(state) is not { } better) return;
        // Any other comparer may find a list equal to itself after a change in it.
        if (HookCall.ArgumentFor(call, hook, "comparer") is { } comparer
            && HookCall.IsInFibra(context.SemanticModel.GetTypeInfo(comparer, context.CancellationToken).Type, "AlwaysChangedComparer")) return;
        context.ReportDiagnostic(Diagnostic.Create(Mutable, HookCall.NameOf(call.Expression)!.GetLocation(),
            state.WithNullableAnnotation(NullableAnnotation.None).ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat), better));
    }

    /// <summary>The immutable type to use instead, without type arguments. Null when the type is fine.</summary>
    internal static string? ImmutableNameFor(ITypeSymbol type) => type switch
    {
        IArrayTypeSymbol => "ImmutableArray",
        INamedTypeSymbol { IsGenericType: true } named when named.ContainingNamespace.ToDisplayString() is "System.Collections.Generic" or "System.Collections.ObjectModel"
            && Immutable.TryGetValue(named.Name, out var better) => better,
        _ => null,
    };
}
