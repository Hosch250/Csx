using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Fibra.Analyzers;

/// <summary>Finds what could keep a call from running exactly once per render.</summary>
internal static class HookPlacement
{
    /// <summary>Where the call is, to finish the sentence "'UseState' is called …". Null when it's fine.</summary>
    public static string? Problem(SyntaxNode call)
    {
        for (var node = call; node.Parent is { } parent and not MemberDeclarationSyntax; node = parent)
            if (Problem(parent, node) is { } problem) return problem;
        return IsAfterReturn(call) ? "after an early return" : null;
    }

    private static string? Problem(SyntaxNode parent, SyntaxNode child) => parent switch
    {
        AnonymousFunctionExpressionSyntax => "in a lambda",
        LocalFunctionStatementSyntax => "in a local function",
        TryStatementSyntax or CatchClauseSyntax or FinallyClauseSyntax => "in a try statement",
        WhileStatementSyntax or DoStatementSyntax => "in a loop",
        CommonForEachStatementSyntax loop when child != loop.Expression => "in a loop",
        ForStatementSyntax loop when child != loop.Declaration && !loop.Initializers.Contains(child) => "in a loop",
        QueryBodySyntax => "in a query",
        _ => IsConditional(parent, child) ? "conditionally" : null,
    };

    private static bool IsConditional(SyntaxNode parent, SyntaxNode child) => parent switch
    {
        IfStatementSyntax statement => child != statement.Condition,
        ConditionalExpressionSyntax conditional => child != conditional.Condition,
        ConditionalAccessExpressionSyntax access => child != access.Expression,
        SwitchSectionSyntax or SwitchExpressionArmSyntax => true,
        BinaryExpressionSyntax binary => child == binary.Right && binary.Kind()
            is SyntaxKind.LogicalAndExpression or SyntaxKind.LogicalOrExpression or SyntaxKind.CoalesceExpression,
        AssignmentExpressionSyntax assignment => child == assignment.Right && assignment.IsKind(SyntaxKind.CoalesceAssignmentExpression),
        _ => false,
    };

    private static bool IsAfterReturn(SyntaxNode call)
    {
        var body = call.FirstAncestorOrSelf<MethodDeclarationSyntax>()?.Body;
        return body is not null && body
            .DescendantNodes(node => node is not (AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax))
            .OfType<ReturnStatementSyntax>().Any(r => r.Span.End <= call.SpanStart);
    }
}
