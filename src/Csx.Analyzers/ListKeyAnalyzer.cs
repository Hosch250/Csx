using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Csx.Analyzers;

/// <summary>Finds elements in lists that have no key (spec 3.4). It sees the calls that markup is lowered to.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ListKeyAnalyzer : DiagnosticAnalyzer
{
    private static readonly DiagnosticDescriptor NoKey = new(
        "CSX1201", "Element in a list without a key", "An element in a list needs a 'key', so that it keeps its state when the list changes",
        "Csx.Lists", DiagnosticSeverity.Warning, isEnabledByDefault: true);

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => [NoKey];

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.Analyze | GeneratedCodeAnalysisFlags.ReportDiagnostics);
        context.RegisterSyntaxNodeAction(AnalyzeFunction, SyntaxKind.SimpleLambdaExpression, SyntaxKind.ParenthesizedLambdaExpression, SyntaxKind.AnonymousMethodExpression);
        context.RegisterSyntaxNodeAction(AnalyzeList, SyntaxKind.CollectionExpression, SyntaxKind.ArrayCreationExpression, SyntaxKind.ImplicitArrayCreationExpression);
        context.RegisterSyntaxNodeAction(AnalyzeQuery, SyntaxKind.QueryExpression);
        context.RegisterSyntaxNodeAction(AnalyzeAdd, SyntaxKind.InvocationExpression);
        context.RegisterSyntaxNodeAction(AnalyzeSet, SyntaxKind.SimpleAssignmentExpression);
        context.RegisterSyntaxNodeAction(AnalyzeYield, SyntaxKind.YieldReturnStatement);
    }

    /// <summary>A function whose results become a list, as in "orders.Select(o => …)".</summary>
    private static void AnalyzeFunction(SyntaxNodeAnalysisContext context)
    {
        var function = (AnonymousFunctionExpressionSyntax)context.Node;
        if (function.Parent is not ArgumentSyntax { Parent: ArgumentListSyntax { Parent: InvocationExpressionSyntax call } }) return;
        var results = ResultsOf(function).SelectMany(Values).ToList();
        if (!results.Any(r => r is InvocationExpressionSyntax)) return;
        if (context.SemanticModel.GetSymbolInfo(call, context.CancellationToken).Symbol is IMethodSymbol method && IsList(method.ReturnType)) Check(results, context);
    }

    private static void AnalyzeList(SyntaxNodeAnalysisContext context)
    {
        var items = context.Node switch
        {
            CollectionExpressionSyntax list => list.Elements.OfType<ExpressionElementSyntax>().Select(e => e.Expression),
            ArrayCreationExpressionSyntax array => array.Initializer?.Expressions ?? default,
            ImplicitArrayCreationExpressionSyntax array => array.Initializer.Expressions,
            _ => [],
        };
        var values = items.SelectMany(Values).ToList();
        if (!values.Any(v => v is InvocationExpressionSyntax)) return;
        var type = context.SemanticModel.GetTypeInfo(context.Node, context.CancellationToken);
        if (IsList(type.Type ?? type.ConvertedType)) Check(values, context);
    }

    /// <summary>"from o in orders select …"</summary>
    private static void AnalyzeQuery(SyntaxNodeAnalysisContext context)
    {
        var body = ((QueryExpressionSyntax)context.Node).Body;
        while (body.Continuation is { } next) body = next.Body;
        if (body.SelectOrGroup is SelectClauseSyntax select) CheckItem(select.Expression, () => TypeOf((ExpressionSyntax)context.Node, context), context);
    }

    /// <summary>"rows.Add(…)", in a loop for example.</summary>
    private static void AnalyzeAdd(SyntaxNodeAnalysisContext context)
    {
        var call = (InvocationExpressionSyntax)context.Node;
        if (HookCall.NameOf(call.Expression)?.Identifier.ValueText is not ("Add" or "Insert" or "Append" or "Prepend") || call.ArgumentList.Arguments.LastOrDefault() is not { } item) return;
        // A list is changed, or one is returned.
        CheckItem(item.Expression, () => context.SemanticModel.GetSymbolInfo(call, context.CancellationToken).Symbol is not IMethodSymbol method ? null
            : IsList(method.ContainingType) ? method.ContainingType : method.ReturnType, context);
    }

    /// <summary>"rows[i] = …"</summary>
    private static void AnalyzeSet(SyntaxNodeAnalysisContext context)
    {
        if (context.Node is AssignmentExpressionSyntax { Left: ElementAccessExpressionSyntax place, Right: var item }) CheckItem(item, () => TypeOf(place.Expression, context), context);
    }

    private static void AnalyzeYield(SyntaxNodeAnalysisContext context)
    {
        if (context.Node is YieldStatementSyntax { Expression: { } item })
            CheckItem(item, () => (context.SemanticModel.GetEnclosingSymbol(context.Node.SpanStart, context.CancellationToken) as IMethodSymbol)?.ReturnType, context);
    }

    private static ITypeSymbol? TypeOf(ExpressionSyntax expression, SyntaxNodeAnalysisContext context) =>
        context.SemanticModel.GetTypeInfo(expression, context.CancellationToken).Type;

    /// <param name="listType">Only asked for when the item can be an element, because that's cheaper to see.</param>
    private static void CheckItem(ExpressionSyntax item, Func<ITypeSymbol?> listType, SyntaxNodeAnalysisContext context)
    {
        var values = Values(item).ToList();
        if (values.Any(v => v is InvocationExpressionSyntax) && IsList(listType())) Check(values, context);
    }

    private static IEnumerable<ExpressionSyntax> ResultsOf(AnonymousFunctionExpressionSyntax function) => function.ExpressionBody is { } result ? [result]
        : function.Block!.DescendantNodes(n => n is not (AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax))
            .OfType<ReturnStatementSyntax>().Select(r => r.Expression).OfType<ExpressionSyntax>();

    /// <summary>What an expression can evaluate to: both sides of "a ? b : c", for example.</summary>
    private static IEnumerable<ExpressionSyntax> Values(ExpressionSyntax expression) => expression switch
    {
        ParenthesizedExpressionSyntax inner => Values(inner.Expression),
        CastExpressionSyntax cast => Values(cast.Expression),
        ConditionalExpressionSyntax conditional => Values(conditional.WhenTrue).Concat(Values(conditional.WhenFalse)),
        SwitchExpressionSyntax choice => choice.Arms.SelectMany(arm => Values(arm.Expression)),
        BinaryExpressionSyntax { RawKind: (int)SyntaxKind.CoalesceExpression } either => Values(either.Left).Concat(Values(either.Right)),
        _ => [expression],
    };

    /// <summary>A sequence of elements. The content of a tag is a list to C# too, but its places don't change.</summary>
    private static bool IsList(ITypeSymbol? type) => type is not null && !HookCall.IsInCsx(type, "Children")
        && (type is IArrayTypeSymbol array ? IsRenderable(array.ElementType)
            : type.AllInterfaces.Concat(type is INamedTypeSymbol own ? [own] : []).Any(i => i is { Name: "IEnumerable", TypeArguments: [var item] } && IsRenderable(item)));

    private static bool IsRenderable(ITypeSymbol type) =>
        type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T, TypeArguments: [var inner] } ? IsRenderable(inner)
            : HookCall.IsInCsx(type, "Node") || HookCall.IsInCsx(type, "Element");

    private static void Check(List<ExpressionSyntax> values, SyntaxNodeAnalysisContext context)
    {
        foreach (var element in values.OfType<InvocationExpressionSyntax>())
        {
            if (element.Expression is not MemberAccessExpressionSyntax tag) continue;
            if (context.SemanticModel.GetSymbolInfo(element, context.CancellationToken).Symbol is not IMethodSymbol method || !HookCall.IsInCsx(method.ReturnType, "Element")) continue;
            var isHtml = HookCall.IsInCsx(method.ContainingType, "Html");
            if (isHtml ? !LacksKey(element) : !method.Parameters.Any(p => p.Name == "key") || HasArgument(element, method, "key")) continue;
            // In "Card.Create(…)", "Card" is the tag's name. A fragment has none, and "Create" stands for its "<".
            var isNamed = !isHtml && !HookCall.IsInCsx(method.ContainingType, "Fragment");
            context.ReportDiagnostic(Diagnostic.Create(NoKey, isNamed ? tag.Expression.GetLocation() : tag.Name.GetLocation()));
        }
    }

    /// <summary>For "Html.li(new() { … })". Props from elsewhere, and spreads such as "[0] = props", may have a key.</summary>
    private static bool LacksKey(InvocationExpressionSyntax element) => element.ArgumentList.Arguments.FirstOrDefault()?.Expression switch
    {
        LiteralExpressionSyntax => true,
        BaseObjectCreationExpressionSyntax { Initializer: { } props } => !props.Expressions.OfType<AssignmentExpressionSyntax>().Any(a =>
            a.Left is IdentifierNameSyntax { Identifier.ValueText: "key" }
            || a.Left is ImplicitElementAccessSyntax { ArgumentList.Arguments: [{ Expression: LiteralExpressionSyntax { RawKind: (int)SyntaxKind.NumericLiteralExpression } }] }),
        _ => false,
    };

    private static bool HasArgument(InvocationExpressionSyntax call, IMethodSymbol method, string name)
    {
        var position = method.Parameters.Select(p => p.Name).ToList().IndexOf(name);
        return call.ArgumentList.Arguments.Select((a, i) => a.NameColon is { } named ? named.Name.Identifier.ValueText == name : i == position).Any(isIt => isIt);
    }
}
