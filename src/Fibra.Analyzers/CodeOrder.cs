using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Fibra.Analyzers;

/// <summary>What has run before a call, in the function that it's in.</summary>
internal static class CodeOrder
{
    /// <summary>The body of the innermost function around the node.</summary>
    public static SyntaxNode FunctionOf(SyntaxNode node) => node.Ancestors().First(n => IsFunction(n) || n is MemberDeclarationSyntax);

    private static bool IsFunction(SyntaxNode node) => node is AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax;

    /// <summary>The statements that always run before the node: the ones above it, in its own block and the blocks around that.</summary>
    public static IEnumerable<StatementSyntax> StatementsBefore(SyntaxNode node)
    {
        var function = FunctionOf(node);
        foreach (var statement in node.Ancestors().TakeWhile(n => n != function).OfType<StatementSyntax>())
        {
            var siblings = statement.Parent switch
            {
                BlockSyntax block => block.Statements,
                SwitchSectionSyntax section => section.Statements,
                _ => default,
            };
            foreach (var sibling in siblings.TakeWhile(s => s != statement)) yield return sibling;
        }
    }

    /// <summary>Whether the function may have waited for something by the time the call runs.</summary>
    public static bool IsAfterAwait(InvocationExpressionSyntax call, SemanticModel model) => FunctionOf(call)
        .DescendantNodes(n => n == FunctionOf(call) || !IsFunction(n)).OfType<AwaitExpressionSyntax>()
        .Any(wait => !wait.Span.Contains(call.Span) && IsBefore(wait, call, model));

    private static bool IsBefore(AwaitExpressionSyntax wait, InvocationExpressionSyntax call, SemanticModel model)
    {
        if (call.Span.Contains(wait.Span)) return true;
        var common = wait.Ancestors().First(n => n.Span.Contains(call.Span));
        // In a loop, what's below the call has run before it too.
        if (wait.SpanStart > call.SpanStart)
            return common.AncestorsAndSelf().TakeWhile(n => !IsFunction(n)).Any(n => n is ForStatementSyntax or CommonForEachStatementSyntax or WhileStatementSyntax or DoStatementSyntax);

        var waitSide = wait.AncestorsAndSelf().First(n => n.Parent == common);
        var callSide = call.AncestorsAndSelf().First(n => n.Parent == common);
        return !AreAlternatives(common, waitSide, callSide) && !Leaves(wait, common, model);
    }

    /// <summary>Whether only one of the two runs.</summary>
    private static bool AreAlternatives(SyntaxNode common, SyntaxNode first, SyntaxNode second) => common switch
    {
        IfStatementSyntax => first is StatementSyntax && second is ElseClauseSyntax,
        ConditionalExpressionSyntax conditional => first != conditional.Condition,
        SwitchStatementSyntax => first is SwitchSectionSyntax && second is SwitchSectionSyntax,
        SwitchExpressionSyntax => first is SwitchExpressionArmSyntax && second is SwitchExpressionArmSyntax,
        _ => false,
    };

    /// <summary>Whether the code around the wait returns or throws before it gets to the common part.</summary>
    private static bool Leaves(AwaitExpressionSyntax wait, SyntaxNode common, SemanticModel model) =>
        wait.Ancestors().TakeWhile(n => n != common).OfType<StatementSyntax>()
            .Any(s => model.AnalyzeControlFlow(s) is { Succeeded: true, EndPointIsReachable: false });
}
