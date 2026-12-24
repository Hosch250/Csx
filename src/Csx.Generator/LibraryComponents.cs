using Csx.Compiler;
using Microsoft.CodeAnalysis;

namespace Csx.Generator;

/// <summary>Finds the components with a [Rest] parameter in referenced assemblies.</summary>
internal static class LibraryComponents
{
    public static ComponentIndex Find(Compilation compilation)
    {
        var components = compilation.SourceModule.ReferencedAssemblySymbols
            .Where(assembly => assembly.Modules.Any(m => m.ReferencedAssemblies.Any(a => a.Name == "Csx.Core")))
            .SelectMany(assembly => Types(assembly.GlobalNamespace))
            .Where(type => type.DeclaredAccessibility == Accessibility.Public)
            .Select(Signature).OfType<ComponentSignature>();
        return new(components);
    }

    private static IEnumerable<INamedTypeSymbol> Types(INamespaceSymbol space) =>
        space.GetTypeMembers().Concat(space.GetNamespaceMembers().SelectMany(Types));

    /// <summary>Null when the type isn't a component with a [Rest] parameter.</summary>
    private static ComponentSignature? Signature(INamedTypeSymbol type)
    {
        if (!HasAttribute(type, "ComponentAttribute")) return null;
        var parameters = type.GetMembers("Create").OfType<IMethodSymbol>().FirstOrDefault()?.Parameters ?? [];
        var rest = parameters.FirstOrDefault(p => HasAttribute(p, "RestAttribute"));
        if (rest is null) return null;

        var kind = rest.Type.Name == "Props" ? RestKind.Component : RestKind.Intrinsic;
        var props = parameters.Where(p => p.Name != rest.Name && p.Name != "key").Select(p => p.Name).ToList();
        return new(type.Name, props, "@" + rest.Name, kind);
    }

    private static bool HasAttribute(ISymbol symbol, string name) =>
        symbol.GetAttributes().Any(a => a.AttributeClass is { ContainingNamespace.Name: "Csx" } type && type.Name == name);
}
