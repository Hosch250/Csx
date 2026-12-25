using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Fibra.Compiler;

/// <summary>A type or component that a file declares outside of other types.</summary>
/// <param name="Kind">As an error message names it: "record" or "component", for example.</param>
public sealed record DeclaredType(string Namespace, string Name, int Arity, string Kind, string Path)
{
    public const string Component = "component", PartialClass = "partial class";

    /// <summary>Null for a node that isn't a type, or is one in another type.</summary>
    /// <param name="defaultNamespace">Used when the type isn't in a namespace declaration.</param>
    public static DeclaredType? From(SyntaxNode node, string path, string defaultNamespace = "")
    {
        if (node.Parent is not (BaseNamespaceDeclarationSyntax or CompilationUnitSyntax)) return null;
        var spaces = node.Ancestors().OfType<BaseNamespaceDeclarationSyntax>().Select(n => n.Name.ToString()).Reverse().ToList();
        var space = spaces.Count == 0 ? defaultNamespace : string.Join(".", spaces);
        return node switch
        {
            TypeDeclarationSyntax t => new(space, t.Identifier.ValueText, t.TypeParameterList?.Parameters.Count ?? 0, KindOf(t), path),
            EnumDeclarationSyntax e => new(space, e.Identifier.ValueText, 0, "enum", path),
            DelegateDeclarationSyntax d => new(space, d.Identifier.ValueText, d.TypeParameterList?.Parameters.Count ?? 0, "delegate", path),
            _ => null,
        };
    }

    private static string KindOf(TypeDeclarationSyntax type) => type switch
    {
        ClassDeclarationSyntax when type.Modifiers.Any(SyntaxKind.PartialKeyword) => PartialClass,
        RecordDeclarationSyntax { ClassOrStructKeyword.RawKind: (int)SyntaxKind.StructKeyword } => "record struct",
        _ => type.Keyword.ValueText,
    };
}
