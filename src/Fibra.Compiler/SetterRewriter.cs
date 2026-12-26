using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace Fibra.Compiler;

/// <summary>
/// Rewrites setX(x => …) to setX.Update(x => …), and onPick={setX} to setX.Invoke if onPick is an Action&lt;T&gt;, when setX
/// comes from "var (x, setX) = UseState(…)" (spec 4.1). It works on syntax alone, so it follows C#'s scopes itself: a
/// parameter or local that shadows the setter isn't rewritten.
/// </summary>
internal static class SetterRewriter
{
    public static MappedText Rewrite(MappedText code, SyntaxNode root, HashSet<TextSpan> callbackNames)
    {
        var setters = root.DescendantNodes().OfType<SingleVariableDesignationSyntax>()
            .Where(IsStateSetter).Select(d => d.Identifier.ValueText).ToImmutableHashSet();
        if (setters.Count == 0) return code;

        var output = new MappedText.Builder("");
        var position = 0;
        foreach (var name in root.DescendantNodes().OfType<IdentifierNameSyntax>())
        {
            if (!setters.Contains(name.Identifier.ValueText) || MemberFor(name) is not { } member) continue;
            if (FindDeclaration(name) is not SingleVariableDesignationSyntax declaration || !IsStateSetter(declaration)) continue;

            // The member stands for the end of the name, so that an error at both is only at the name.
            output.Add(code, TextSpan.FromBounds(position, name.Span.End)).AddFor(new(code.ToSource(name.Span).End - 1, 0), member);
            position = name.Span.End;
        }
        return output.Add(code, TextSpan.FromBounds(position, code.Text.Length)).Build();

        string? MemberFor(IdentifierNameSyntax name) =>
            name.Parent is InvocationExpressionSyntax { ArgumentList.Arguments: [{ Expression: AnonymousFunctionExpressionSyntax }] } call && call.Expression == name ? ".Update"
            : code.ToCopiedSource(name.Span) is { } source && callbackNames.Contains(source) ? ".Invoke"
            : null;
    }

    /// <summary>Matches setX in "var (x, setX) = UseState(…)".</summary>
    private static bool IsStateSetter(SingleVariableDesignationSyntax designation) =>
        designation.Parent is ParenthesizedVariableDesignationSyntax { Variables: { Count: 2 } variables, Parent: DeclarationExpressionSyntax { Parent: AssignmentExpressionSyntax { Right: InvocationExpressionSyntax call } } }
        && variables[1] == designation
        && MethodName(call.Expression) == "UseState";

    private static string? MethodName(ExpressionSyntax expression) => expression switch
    {
        SimpleNameSyntax name => name.Identifier.ValueText,
        MemberAccessExpressionSyntax access => access.Name.Identifier.ValueText,
        _ => null,
    };

    /// <summary>The innermost declaration of the name whose scope includes this use.</summary>
    private static SyntaxNode? FindDeclaration(IdentifierNameSyntax use)
    {
        for (var scope = use.Parent; scope is not null; scope = scope.Parent)
        {
            if (!IsScope(scope)) continue;
            var declaration = scope.DescendantNodes(node => node == scope || !IsScope(node))
                .FirstOrDefault(node => DeclaredName(node) == use.Identifier.ValueText);
            if (declaration is not null) return declaration;
        }
        return null;
    }

    private static bool IsScope(SyntaxNode node) => node is
        BlockSyntax or SwitchSectionSyntax or SwitchExpressionArmSyntax or ForStatementSyntax or CommonForEachStatementSyntax or
        UsingStatementSyntax or CatchClauseSyntax or AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax or
        BaseMethodDeclarationSyntax or TypeDeclarationSyntax or CompilationUnitSyntax;

    private static string? DeclaredName(SyntaxNode node) => node switch
    {
        SingleVariableDesignationSyntax d => d.Identifier.ValueText,
        VariableDeclaratorSyntax d => d.Identifier.ValueText,
        ParameterSyntax d => d.Identifier.ValueText,
        ForEachStatementSyntax d => d.Identifier.ValueText,
        CatchDeclarationSyntax d => d.Identifier.ValueText,
        LocalFunctionStatementSyntax d => d.Identifier.ValueText,
        _ => null,
    };
}
