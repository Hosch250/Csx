using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Fibra.Compiler;

/// <summary>Writes the other half of a context class: "Create", which its tag lowers to, and the hook "Use" (spec 4.5).</summary>
public static class ContextWriter
{
    /// <summary>The T of a class that extends Context&lt;T&gt;, by its written name. Null for other types.</summary>
    public static TypeSyntax? ValueTypeOf(MemberDeclarationSyntax member) =>
        member is ClassDeclarationSyntax { TypeParameterList: null } type && type.BaseList?.Types.FirstOrDefault()?.Type is { } baseType
        && (baseType is QualifiedNameSyntax qualified ? qualified.Right : baseType)
            is GenericNameSyntax { Identifier.ValueText: "Context", TypeArgumentList.Arguments: [var value] } ? value : null;

    public static bool HasDefault(ClassDeclarationSyntax context) => context.Members.Any(member =>
        member.Modifiers.Any(SyntaxKind.StaticKeyword) && member switch
        {
            PropertyDeclarationSyntax property => property.Identifier.ValueText == "Default",
            FieldDeclarationSyntax field => field.Declaration.Variables.Any(v => v.Identifier.ValueText == "Default"),
            _ => false,
        });

    public static string NoDefaultMessage(ClassDeclarationSyntax context) =>
        $"The context '{context.Identifier.ValueText}' needs a static property 'Default': what 'Use()' returns when no value is provided.";

    public static string Write(string name, string valueType) => $$"""

        partial class {{name}}
        {
            public static global::Fibra.Element Create({{valueType}} value, global::Fibra.Children children = default, object? key = null) =>
                new global::Fibra.ContextElement<{{valueType}}>(typeof({{name}}), value, children, key);
            /// <summary>The nearest value provided for this context, or the default. A hook.</summary>
            public static {{valueType}} Use() => global::Fibra.Context.Read<{{valueType}}>(typeof({{name}}), static () => Default);
        }

        """;
}
