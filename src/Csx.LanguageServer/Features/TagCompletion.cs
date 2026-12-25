using Csx.Compiler;
using Csx.LanguageServer.Protocol;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Csx.LanguageServer;

/// <summary>The names that can follow "&lt;": HTML elements, and components.</summary>
internal static class TagCompletion
{
    public static async Task<IReadOnlyList<CompletionItem>> GetAsync(Completion.Request request, MarkupElement element, CancellationToken cancel)
    {
        if (request.File.ToCode(request.Position) is not { } position || await request.Document.GetSemanticModelAsync(cancel) is not { } model) return [];

        var typed = request.File.Text.ToString(new(element.NameSpan.Start, request.Position - element.NameSpan.Start));
        if (typed.LastIndexOf('.') is >= 0 and var dot)
        {
            var qualifier = SyntaxFactory.ParseName(typed[..dot]);
            var container = model.GetSpeculativeSymbolInfo(position, qualifier, SpeculativeBindingOption.BindAsTypeOrNamespace).Symbol as INamespaceOrTypeSymbol;
            return container is null ? [] : Items(request, model.LookupNamespacesAndTypes(position, container), "1").ToList();
        }

        var inScope = model.LookupNamespacesAndTypes(position).Concat(model.LookupSymbols(position).Where(IsComponentValue)).ToList();
        var html = model.Compilation.GetTypeByMetadataName("Csx.Html")?.GetMembers().OfType<IMethodSymbol>()
            .Where(m => m.ReturnType.Name == "Element" && char.IsLower(m.Name[0])).DistinctBy(m => m.Name) ?? [];
        return
        [
            .. Items(request, inScope, "1"),
            .. html.Select(m => Item(request, m.Name, CompletionItemKind.Property, "HTML", "2")),
            .. OtherComponents(model, inScope, position).Select(type => Item(request, type.ToDisplayString(NameOnly), CompletionItemKind.Class, type.ContainingNamespace.ToDisplayString(), "3")),
        ];
    }

    private static readonly SymbolDisplayFormat NameOnly = SymbolDisplayFormat.CSharpErrorMessageFormat.WithGenericsOptions(SymbolDisplayGenericsOptions.None);

    private static IEnumerable<CompletionItem> Items(Completion.Request request, IEnumerable<ISymbol> symbols, string sort)
    {
        foreach (var named in symbols.Where(IsVisible).GroupBy(s => s.Name))
        {
            if (named.FirstOrDefault(s => IsComponentValue(s) || (s is INamedTypeSymbol type && TagSymbols.CreateOf(type) is not null)) is { } component)
                yield return Item(request, named.Key, CompletionItemKind.Class, "component", sort);
            else if (named.OfType<INamespaceSymbol>().Any(HasComponents))
                yield return Item(request, named.Key, CompletionItemKind.Module, "namespace", "4");
        }
    }

    private static CompletionItem Item(Completion.Request request, string name, CompletionItemKind kind, string detail, string sort) =>
        new(name, kind) { Detail = detail, SortText = sort + name, TextEdit = new(request.Name, name) };

    /// <summary>A variable that holds a component (spec 2.4). A tag's name must start uppercase.</summary>
    private static bool IsComponentValue(ISymbol symbol) => char.IsUpper(symbol.Name.FirstOrDefault()) && symbol switch
    {
        ILocalSymbol local => local.Type.Name == "Component",
        IParameterSymbol parameter => parameter.Type.Name == "Component",
        _ => false,
    };

    private static bool IsVisible(ISymbol symbol) => !symbol.Name.StartsWith("__", StringComparison.Ordinal);

    private static bool HasComponents(INamespaceSymbol space) =>
        space.GetTypeMembers().Any(RelatedSymbols.IsComponent) || space.GetNamespaceMembers().Any(HasComponents);

    /// <summary>Those that need a using directive or, as offered here, their full name.</summary>
    private static IEnumerable<INamedTypeSymbol> OtherComponents(SemanticModel model, List<ISymbol> inScope, int position)
    {
        var known = inScope.OfType<INamedTypeSymbol>().ToHashSet<ISymbol>(SymbolEqualityComparer.Default);
        return model.Compilation.SourceModule.ReferencedAssemblySymbols
            .Where(a => a.Modules.Any(m => m.ReferencedAssemblies.Any(r => r.Name == "Csx.Core")))
            .Append(model.Compilation.Assembly)
            .SelectMany(a => TypesIn(a.GlobalNamespace))
            .Where(type => RelatedSymbols.IsComponent(type) && !known.Contains(type) && model.IsAccessible(position, type))
            .DistinctBy(type => type.ToDisplayString(NameOnly));
    }

    private static IEnumerable<INamedTypeSymbol> TypesIn(INamespaceSymbol space) =>
        space.GetTypeMembers().Concat(space.GetNamespaceMembers().SelectMany(TypesIn));
}
