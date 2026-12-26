using Fibra.LanguageServer.Protocol;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Fibra.LanguageServer.Features.Usings;

/// <summary>Types from namespaces that the file doesn't import. Roslyn only offers those to its own editors.</summary>
internal static class TypeCompletion
{
    /// <summary>Only those that start with the same letter as what's typed, because there are thousands.</summary>
    /// <param name="offered">Roslyn's items, which show whether a type can be here.</param>
    public static async Task<IEnumerable<CompletionItem>> GetAsync(Completion.Request request, IReadOnlyCollection<CompletionItem> offered, CancellationToken cancel)
    {
        var start = request.File.Text.ToOffset(request.Name.Start);
        if (start == request.Position || !TakesTypes(offered)) return [];
        if (request.File.ToCode(request.Position) is not { } position || await request.Document.GetSemanticModelAsync(cancel) is not { } model) return [];
        var parent = (await model.SyntaxTree.GetRootAsync(cancel)).FindToken(position - 1).Parent;
        if (parent is null || parent.AncestorsAndSelf().Any(n => n is UsingDirectiveSyntax or AttributeSyntax or QualifiedNameSyntax)) return [];

        var first = char.ToUpperInvariant(request.File.Text[start]);
        return [.. Imports.Namespaces(model.Compilation).SelectMany(space => space.GetTypeMembers())
            .Where(type => char.ToUpperInvariant(type.Name.FirstOrDefault()) == first && Imports.IsMissing(model, position, type))
            .DistinctBy(type => (type.ContainingNamespace.ToDisplayString(), type.Name, type.Arity > 0))
            .Select(type => Item(request, model, position, type))];
    }

    /// <summary>After a dot, there are no keywords. Where a new name goes, there are no namespaces.</summary>
    public static bool TakesTypes(IReadOnlyCollection<CompletionItem> offered) =>
        offered.Any(i => i.Kind == CompletionItemKind.Module) && offered.Any(i => i.Kind == CompletionItemKind.Class) && offered.Any(i => i.Kind == CompletionItemKind.Keyword);

    private static CompletionItem Item(Completion.Request request, SemanticModel model, int position, INamedTypeSymbol type)
    {
        var kind = type.TypeKind switch
        {
            TypeKind.Struct => CompletionItemKind.Struct,
            TypeKind.Interface => CompletionItemKind.Interface,
            TypeKind.Enum => CompletionItemKind.Enum,
            _ => CompletionItemKind.Class,
        };
        // After everything that needs no using directive.
        return request.Import(model, position, type, new(type.Name + (type.Arity > 0 ? "<>" : ""), kind) { FilterText = type.Name, SortText = "~" + type.Name });
    }
}
