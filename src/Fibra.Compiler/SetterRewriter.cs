using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace Fibra.Compiler;

/// <summary>
/// Rewrites setX(x => …) to setX.Update(x => …) when setX comes from "var (x, setX) = UseState(…)" (spec 4.1). It works
/// on syntax alone, so it follows C#'s scopes itself: a parameter or local that shadows the setter isn't rewritten.
/// </summary>
internal static class SetterRewriter
{
    public static MappedText Rewrite(MappedText code, SyntaxNode root)
    {
        var setters = root.DescendantNodes().OfType<SingleVariableDesignationSyntax>()
            .Where(IsStateSetter).Select(d => d.Identifier.ValueText).ToImmutableHashSet();
        if (setters.Count == 0) return code;

        var output = new MappedText.Builder("");
        var position = 0;
        foreach (var call in root.DescendantNodes().OfType<InvocationExpressionSyntax>().OrderBy(c => c.Expression.Span.End))
        {
            if (call.Expression is not IdentifierNameSyntax name || !setters.Contains(name.Identifier.ValueText)) continue;
            if (call.ArgumentList.Arguments is not [{ Expression: AnonymousFunctionExpressionSyntax }]) continue;
            if (FindDeclaration(name) is not SingleVariableDesignationSyntax declaration || !IsStateSetter(declaration)) continue;

            output.Add(code, TextSpan.FromBounds(position, name.Span.End)).Add(".Update");
            position = name.Span.End;
        }
        return output.Add(code, TextSpan.FromBounds(position, code.Text.Length)).Build();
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
