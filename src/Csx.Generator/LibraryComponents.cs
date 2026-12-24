using Csx.Compiler;
using Microsoft.CodeAnalysis;

namespace Csx.Generator;

/// <summary>Finds the components in referenced assemblies that code here needs to know more about.</summary>
internal static class LibraryComponents
{
    /// <summary>Those with a [Rest] parameter.</summary>
    public static ComponentIndex Find(Compilation compilation) =>
        new(Libraries(compilation).SelectMany(PublicTypes).Select(Signature).OfType<ComponentSignature>());

    /// <summary>The generated classes that [Lazy] components are reached through.</summary>
    public static IEnumerable<(INamedTypeSymbol Type, string Component)> LazyEntries(Compilation compilation) =>
        from assembly in Libraries(compilation)
        where HasAttribute(assembly, "LazyAssemblyAttribute")
        from type in PublicTypes(assembly)
        let component = LazyComponent(type)
        where component is not null
        select (type, component);

    private static IEnumerable<IAssemblySymbol> Libraries(Compilation compilation) => compilation.SourceModule.ReferencedAssemblySymbols
        .Where(assembly => assembly.Modules.Any(m => m.ReferencedAssemblies.Any(a => a.Name == "Csx.Core")));

    private static IEnumerable<INamedTypeSymbol> PublicTypes(IAssemblySymbol assembly) =>
        Types(assembly.GlobalNamespace).Where(type => type.DeclaredAccessibility == Accessibility.Public);

    private static IEnumerable<INamedTypeSymbol> Types(INamespaceSymbol space) =>
        space.GetTypeMembers().Concat(space.GetNamespaceMembers().SelectMany(Types));

    /// <summary>Null when the type isn't a component with a [Rest] parameter.</summary>
    private static ComponentSignature? Signature(INamedTypeSymbol type)
    {
        var name = LazyComponent(type) ?? type.Name;
        if (name == type.Name && !HasAttribute(type, "ComponentAttribute")) return null;
        var parameters = type.GetMembers("Create").OfType<IMethodSymbol>().FirstOrDefault()?.Parameters ?? [];
        var rest = parameters.FirstOrDefault(p => HasAttribute(p, "RestAttribute"));
        if (rest is null) return null;

        var kind = rest.Type.Name == "Props" ? RestKind.Component : RestKind.Intrinsic;
        var props = parameters.Where(p => p.Name != rest.Name && p.Name != "key").Select(p => p.Name).ToList();
        return new(name, props, "@" + rest.Name, kind, rest.Type.Name);
    }

    /// <summary>The component's name when the type is its lazy entry.</summary>
    private static string? LazyComponent(INamedTypeSymbol type) =>
        FindAttribute(type, "LazyEntryAttribute")?.ConstructorArguments[0].Value as string;

    public static bool HasAttribute(ISymbol symbol, string name) => FindAttribute(symbol, name) is not null;

    private static AttributeData? FindAttribute(ISymbol symbol, string name) =>
        symbol.GetAttributes().FirstOrDefault(a => a.AttributeClass is { ContainingNamespace.Name: "Csx" } type && type.Name == name);
}
