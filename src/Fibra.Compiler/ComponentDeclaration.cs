using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Fibra.Compiler;

/// <summary>
/// A top-level function. Roslyn parses one as a local function or as a method, depending on its modifiers and namespace.
/// </summary>
internal sealed record ComponentDeclaration(
    MemberDeclarationSyntax Node, SyntaxList<AttributeListSyntax> Attributes, SyntaxTokenList Modifiers,
    TypeSyntax ReturnType, SyntaxToken Identifier, TypeParameterListSyntax? TypeParameters, ParameterListSyntax ParameterList,
    SyntaxList<TypeParameterConstraintClauseSyntax> Constraints, BlockSyntax? Body, ArrowExpressionClauseSyntax? ExpressionBody)
{
    public string Name => Identifier.ValueText;
    /// <summary>Whether its code loads on demand (spec 5.11).</summary>
    public bool IsLazy => HasAttribute(Attributes, "Lazy");
    public IReadOnlyList<Prop> Props { get; } = ParameterList.Parameters.Where(p => p.Type is not null).Select(p => new Prop(p)).ToList();

    public static ComponentDeclaration? From(MemberDeclarationSyntax member) => member switch
    {
        GlobalStatementSyntax { Statement: LocalFunctionStatementSyntax f } => new(
            member, f.AttributeLists, f.Modifiers, f.ReturnType, f.Identifier, f.TypeParameterList, f.ParameterList,
            f.ConstraintClauses, f.Body, f.ExpressionBody),
        MethodDeclarationSyntax m => new(
            member, m.AttributeLists, m.Modifiers, m.ReturnType, m.Identifier, m.TypeParameterList, m.ParameterList,
            m.ConstraintClauses, m.Body, m.ExpressionBody),
        _ => null,
    };

    public ComponentSignature Signature
    {
        get
        {
            var rest = Props.FirstOrDefault(p => p.IsRest);
            var kind = rest is null ? RestKind.None : rest.IsIntrinsicProps ? RestKind.Intrinsic : RestKind.Component;
            return new(Name, Props.Where(p => p != rest).Select(p => p.PlainName).ToList(), rest?.Name ?? "", kind, rest?.TypeName ?? "", IsLazy,
                Props.FirstOrDefault(p => p.PlainName == "children" && p.IsFunction)?.Type.ToString().TrimEnd('?'),
                Props.Where(p => p.IsCallback).Select(p => p.PlainName).ToList());
        }
    }

    /// <summary>By its written name, because the lowering runs before C# binds names.</summary>
    internal static bool HasAttribute(SyntaxList<AttributeListSyntax> lists, string name) => lists.SelectMany(list => list.Attributes)
        .Any(a => (a.Name is QualifiedNameSyntax q ? q.Right : a.Name).ToString() is var text && (text == name || text == name + "Attribute"));
}

/// <summary>A component's parameter.</summary>
internal sealed record Prop(ParameterSyntax Parameter)
{
    /// <summary>As C# needs it, with any "@".</summary>
    public string Name => Parameter.Identifier.Text;
    public string PlainName => Parameter.Identifier.ValueText;
    public TypeSyntax Type => Parameter.Type!;
    public bool IsRest => HasAttribute("Rest");

    /// <summary>[Rest] for an HTML element's props, such as "Html.ButtonProps?", and not for a component's "Card.Props".</summary>
    public bool IsIntrinsicProps => TypeName is not "Props" && TypeName.EndsWith("Props", StringComparison.Ordinal);

    /// <summary>Only for .NET's own delegates: whether another type is one isn't known before C# binds names.</summary>
    public bool IsFunction => TypeName is "Func" or "Action";

    /// <summary>An Action&lt;T&gt;.</summary>
    public bool IsCallback => LastName is GenericNameSyntax { Identifier.ValueText: "Action", TypeArgumentList.Arguments.Count: 1 };

    /// <summary>The type's last name, without "?".</summary>
    public string TypeName => LastName?.Identifier.ValueText ?? "";

    private SimpleNameSyntax? LastName
    {
        get
        {
            var type = Type is NullableTypeSyntax nullable ? nullable.ElementType : Type;
            return type is QualifiedNameSyntax qualified ? qualified.Right : type as SimpleNameSyntax;
        }
    }

    /// <summary>A default other than null, which the component applies itself (spec 2.3).</summary>
    public ExpressionSyntax? Default => Parameter.Default?.Value is { } value
        && !value.IsKind(SyntaxKind.NullLiteralExpression) && !value.IsKind(SyntaxKind.DefaultLiteralExpression)
        && value is not DefaultExpressionSyntax ? value : null;

    public bool IsRequired => HasAttribute("RequiredProp") || (Parameter.Default is null && Type is not NullableTypeSyntax);

    private bool HasAttribute(string name) => ComponentDeclaration.HasAttribute(Parameter.AttributeLists, name);
}
