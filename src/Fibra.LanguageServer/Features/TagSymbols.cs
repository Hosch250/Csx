using Fibra.Compiler;
using Fibra.LanguageServer.Workspaces;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Fibra.LanguageServer.Features;

/// <summary>What the tags in markup stand for in C#.</summary>
internal static class TagSymbols
{
    /// <summary>
    /// The method that a tag lowers to: "Html.div", or a component's "Create", whose parameters are the props. Found even
    /// when the props are wrong. Null when there's no such tag.
    /// </summary>
    public static IMethodSymbol? MethodOf(MarkupElement element, CsxFile file, SemanticModel model)
    {
        if (element.Name == "" || file.ToCode(element.NameSpan.End) is not { } position) return null;
        var name = model.SyntaxTree.GetRoot().FindToken(position - 1).Parent;
        var callee = name?.AncestorsAndSelf().OfType<InvocationExpressionSyntax>().FirstOrDefault()?.Expression;
        if (callee is not MemberAccessExpressionSyntax access) return null;

        if (model.GetMemberGroup(access).OfType<IMethodSymbol>().FirstOrDefault() is not { } method) return null;
        // "CreateFrom", for a tag with a spread, has the props in one parameter.
        return method.Name == "CreateFrom" ? CreateOf(method.ContainingType) : method;
    }

    /// <summary>Null when the type can't be used as a tag.</summary>
    public static IMethodSymbol? CreateOf(INamedTypeSymbol type) => type.GetMembers("Create").OfType<IMethodSymbol>()
        .FirstOrDefault(m => m is { IsStatic: true, DeclaredAccessibility: Accessibility.Public, ReturnType.Name: "Element" } && IsFibra(m.ReturnType));

    /// <summary>The methods for HTML and SVG elements, such as "Html.div".</summary>
    public static IEnumerable<IMethodSymbol> HtmlTags(Compilation compilation) => compilation.GetTypeByMetadataName("Fibra.Html")?.GetMembers().OfType<IMethodSymbol>()
        .Where(m => m.ReturnType.Name == "Element" && char.IsLower(m.Name[0])).DistinctBy(m => m.Name) ?? [];

    /// <summary>The settable attributes of an HTML element, or of a component's [Rest] parameter for one.</summary>
    public static IEnumerable<IPropertySymbol> AttributesOf(ITypeSymbol propsType)
    {
        for (var type = propsType; type is not null; type = type.BaseType)
            foreach (var property in type.GetMembers().OfType<IPropertySymbol>())
                if (property is { IsIndexer: false, SetMethod: not null, DeclaredAccessibility: Accessibility.Public }) yield return property;
    }

    public static bool IsIntrinsicProps(ITypeSymbol type) =>
        IsFibra(type) && type.ContainingType?.Name == "Html" && type.Name.EndsWith("Props", StringComparison.Ordinal);

    public static bool IsRest(IParameterSymbol parameter) => HasAttribute(parameter, "RestAttribute");

    public static bool HasAttribute(ISymbol symbol, string name) =>
        symbol.GetAttributes().Any(a => a.AttributeClass is { } type && type.Name == name && IsFibra(type));

    private static bool IsFibra(ITypeSymbol type) =>
        type.ContainingNamespace is { Name: "Fibra", ContainingNamespace.IsGlobalNamespace: true };
}
