using System.Runtime.CompilerServices;
using Fibra.Compiler;
using Microsoft.CodeAnalysis;

namespace Fibra.Generator;

/// <summary>Finds the components in referenced assemblies that code here needs to know more about.</summary>
public static class LibraryComponents
{
    private static readonly ConditionalWeakTable<IAssemblySymbol, HtmlCatalog> Catalogs = new();

    public static ComponentIndex Find(Compilation compilation)
    {
        var html = compilation.SourceModule.ReferencedAssemblySymbols.FirstOrDefault(a => a.Name == "Fibra.Html");
        return new(Libraries(compilation).SelectMany(PublicTypes).Select(Signature).OfType<ComponentSignature>(),
            html is null ? null : Catalogs.GetValue(html, ReadCatalog));
    }

    private static HtmlCatalog ReadCatalog(IAssemblySymbol assembly)
    {
        if (assembly.GetTypeByMetadataName("Fibra.Html") is not { } html) return new(new Dictionary<string, string>(), new Dictionary<string, HashSet<string>>());
        var elements = html.GetMembers().OfType<IMethodSymbol>().Where(m => m is { DeclaredAccessibility: Accessibility.Public, ReturnType.Name: "Element", Parameters: [{ Name: "props" }, ..] });
        var props = html.GetTypeMembers().Where(t => t.Name.EndsWith("Props", StringComparison.Ordinal));
        return new(elements.ToDictionary(m => m.Name, m => m.Parameters[0].Type.Name), props.ToDictionary(t => t.Name, AttributesOf));
    }

    private static HashSet<string> AttributesOf(INamedTypeSymbol props)
    {
        var names = new HashSet<string>();
        for (var type = props; type is not null; type = type.BaseType)
            names.UnionWith(type.GetMembers().OfType<IPropertySymbol>().Where(p => p is { IsIndexer: false, SetMethod: not null, DeclaredAccessibility: Accessibility.Public }).Select(p => p.Name));
        return names;
    }

    /// <summary>The generated classes that [Lazy] components are reached through.</summary>
    public static IEnumerable<(INamedTypeSymbol Type, string Component)> LazyEntries(Compilation compilation) =>
        from assembly in Libraries(compilation)
        where HasAttribute(assembly, "LazyAssemblyAttribute")
        from type in PublicTypes(assembly)
        let component = LazyComponent(type)
        where component is not null
        select (type, component);

    private static IEnumerable<IAssemblySymbol> Libraries(Compilation compilation) => compilation.SourceModule.ReferencedAssemblySymbols
        .Where(assembly => assembly.Modules.Any(m => m.ReferencedAssemblies.Any(a => a.Name == "Fibra.Core")));

    private static IEnumerable<INamedTypeSymbol> PublicTypes(IAssemblySymbol assembly) =>
        Types(assembly.GlobalNamespace).Where(type => type.DeclaredAccessibility == Accessibility.Public);

    private static IEnumerable<INamedTypeSymbol> Types(INamespaceSymbol space) =>
        space.GetTypeMembers().Concat(space.GetNamespaceMembers().SelectMany(Types));

    /// <summary>Null when the type isn't a component.</summary>
    private static ComponentSignature? Signature(INamedTypeSymbol type)
    {
        var name = LazyComponent(type) ?? type.Name;
        if (name == type.Name && !HasAttribute(type, "ComponentAttribute")) return null;
        if (type.GetMembers("Create").OfType<IMethodSymbol>().FirstOrDefault()?.Parameters is not { } parameters) return null;
        var rest = parameters.FirstOrDefault(p => HasAttribute(p, "RestAttribute"));

        var kind = rest is null ? RestKind.None : rest.Type.Name == "Props" ? RestKind.Component : RestKind.Intrinsic;
        var props = parameters.Where(p => p.Name != rest?.Name && p.Name != "key").Select(p => p.Name).ToList();
        var children = parameters.FirstOrDefault(p => p.Name == "children") is { } parameter ? PropType(parameter) : null;
        var callbacks = parameters.Where(p => PropType(p) is INamedTypeSymbol { Name: "Action", Arity: 1, ContainingNamespace.Name: "System" });
        return new(name, props, rest is null ? "" : "@" + rest.Name, kind, rest?.Type.Name ?? "",
            ChildrenFunction: children?.TypeKind == TypeKind.Delegate ? children.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat).TrimEnd('?') : null,
            Callbacks: callbacks.Select(p => p.Name).ToList());
    }

    /// <summary>A prop with a default is an Optional&lt;T&gt; parameter.</summary>
    private static ITypeSymbol PropType(IParameterSymbol parameter) =>
        parameter.Type is INamedTypeSymbol { Name: "Optional", TypeArguments: [var inner] } ? inner : parameter.Type;

    /// <summary>The component's name when the type is its lazy entry.</summary>
    private static string? LazyComponent(INamedTypeSymbol type) =>
        FindAttribute(type, "LazyEntryAttribute")?.ConstructorArguments[0].Value as string;

    public static bool HasAttribute(ISymbol symbol, string name) => FindAttribute(symbol, name) is not null;

    private static AttributeData? FindAttribute(ISymbol symbol, string name) =>
        symbol.GetAttributes().FirstOrDefault(a => a.AttributeClass is { ContainingNamespace.Name: "Fibra" } type && type.Name == name);
}
