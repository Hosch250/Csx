using Fibra.LanguageServer.Workspaces;
using Microsoft.CodeAnalysis;

namespace Fibra.LanguageServer.Features;

/// <summary>
/// One component or prop in a .csxm file becomes several C# symbols: the class, its helpers and the proxies of a [Lazy]
/// component, and in each of them a parameter or property per prop. This finds all from any one.
/// </summary>
internal static class RelatedSymbols
{
    public static async Task<IReadOnlyList<ISymbol>> ExpandAsync(Snapshot snapshot, ISymbol symbol, CancellationToken cancel)
    {
        symbol = symbol.OriginalDefinition;
        if (symbol is INamedTypeSymbol type && IsComponent(type)) return await ClassesOfAsync(snapshot, type, cancel);
        if (ComponentOfProp(symbol) is not { } component) return [symbol];
        return [.. (await ClassesOfAsync(snapshot, component, cancel)).SelectMany(c => PropSymbols(c, symbol.Name))];
    }

    /// <summary>Whether it's the class of a component, or a proxy for one.</summary>
    public static bool IsComponent(INamedTypeSymbol type) =>
        TagSymbols.HasAttribute(type, "ComponentAttribute") || TagSymbols.HasAttribute(type, "LazyProxyAttribute");

    /// <summary>Null when the symbol isn't a prop. A helper class stands for its component.</summary>
    private static INamedTypeSymbol? ComponentOfProp(ISymbol symbol)
    {
        var type = symbol switch
        {
            IParameterSymbol { ContainingSymbol: IMethodSymbol { Name: "Body" or "Create" } method } => method.ContainingType,
            IPropertySymbol { ContainingType: { Name: "Props", ContainingType: { } component } } => component,
            _ => null,
        };
        if (type is null || IsComponent(type)) return type;
        return HelperNames(type.Name).SelectMany(name => type.ContainingNamespace.GetTypeMembers(name)).FirstOrDefault(IsComponent);
    }

    private static readonly string[] HelperEndings = ["Value", "Entry", "Code"];

    /// <summary>"Card" for "__CardValue", "__CardEntry" and "__CardCode".</summary>
    private static IEnumerable<string> HelperNames(string name) => HelperEndings
        .Where(end => name.StartsWith("__", StringComparison.Ordinal) && name.EndsWith(end, StringComparison.Ordinal))
        .Select(end => name[2..^end.Length]);

    /// <summary>Its classes in every project, helpers included.</summary>
    private static async Task<IReadOnlyList<INamedTypeSymbol>> ClassesOfAsync(Snapshot snapshot, INamedTypeSymbol component, CancellationToken cancel)
    {
        var space = component.ContainingNamespace.IsGlobalNamespace ? "" : component.ContainingNamespace.ToDisplayString();
        string[] names = [component.Name, $"__{component.Name}Value", $"__{component.Name}Entry", $"__{component.Name}Code"];
        var found = new List<INamedTypeSymbol>();
        foreach (var project in snapshot.Projects.Keys)
        {
            if (await snapshot.Solution.GetProject(project)!.GetCompilationAsync(cancel) is not { } compilation) continue;
            if (FindNamespace(compilation.Assembly.GlobalNamespace, space) is { } inProject)
                found.AddRange(names.SelectMany(name => inProject.GetTypeMembers(name)).Where(t => t.Name != component.Name || IsComponent(t)));
        }
        return found.Count == 0 ? [component] : found;
    }

    private static INamespaceSymbol? FindNamespace(INamespaceSymbol root, string name) =>
        name == "" ? root : name.Split('.').Aggregate((INamespaceSymbol?)root, (space, part) =>
            space?.GetNamespaceMembers().FirstOrDefault(n => n.Name == part));

    private static IEnumerable<ISymbol> PropSymbols(INamedTypeSymbol type, string prop) => type.GetMembers().OfType<IMethodSymbol>()
        .Where(m => m.Name is "Body" or "Create").SelectMany(m => m.Parameters).Cast<ISymbol>()
        .Concat(type.GetTypeMembers("Props").SelectMany(p => p.GetMembers()).OfType<IPropertySymbol>())
        .Where(s => s.Name == prop);
}
