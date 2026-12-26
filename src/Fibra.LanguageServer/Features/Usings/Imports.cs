using Microsoft.CodeAnalysis;

namespace Fibra.LanguageServer.Features.Usings;

/// <summary>Types that exist but need a using directive.</summary>
internal static class Imports
{
    /// <summary>Every namespace, those of references included.</summary>
    public static IEnumerable<INamespaceSymbol> Namespaces(Compilation compilation) => Below(compilation.GlobalNamespace);

    private static IEnumerable<INamespaceSymbol> Below(INamespaceSymbol space) =>
        space.GetNamespaceMembers().SelectMany(inner => Below(inner).Prepend(inner));

    public static bool IsMissing(SemanticModel model, int position, INamedTypeSymbol type) =>
        type.CanBeReferencedByName && model.IsAccessible(position, type)
        && !model.LookupNamespacesAndTypes(position, name: type.Name).Contains(type, SymbolEqualityComparer.Default);

    /// <summary>What to write for the type, and the namespace to import. Its full name and null if the short one means something else here.</summary>
    public static (string Text, string? Namespace) Reference(SemanticModel model, int position, INamedTypeSymbol type)
    {
        var space = type.ContainingNamespace.ToDisplayString();
        return model.LookupSymbols(position, name: type.Name).IsEmpty ? (type.Name, space) : ($"{space}.{type.Name}", null);
    }
}
