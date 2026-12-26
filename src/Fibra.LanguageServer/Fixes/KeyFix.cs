using Fibra.CodeFixes;
using Fibra.Compiler;
using Fibra.LanguageServer.Features;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace Fibra.LanguageServer.Fixes;

/// <summary>CSX1201: adds a key to an element in a list, when the item has one.</summary>
internal static class KeyFix
{
    private static readonly string[] Names = ["Id", "Key"];

    public static TextFix? Find(CheckedFile check, Diagnostic diagnostic, CancellationToken cancel)
    {
        var start = check.File.Code.ToSource(diagnostic.Location.SourceSpan).Start;
        if (check.File.Elements.FirstOrDefault(e => e.NameSpan.Start == start) is not { } element) return null;
        var node = check.Model.SyntaxTree.GetRoot(cancel).FindNode(diagnostic.Location.SourceSpan);
        return KeyFor(node, check.Model, cancel) is { } key ? Add(element, $" key={{{key}}}") : null;
    }

    private static TextFix Add(MarkupElement element, string attribute)
    {
        const string title = "Add a key";
        // "<>" can't have attributes, but "<Fragment>" can.
        if (element.Name == "") return new(title, new TextChange(new(element.NameSpan.End, 0), "Fragment" + attribute), new TextChange(new(element.Span.End - 1, 0), "Fragment"));
        // First, as is usual, but an attribute before a spread would be overwritten.
        var at = element.Attributes.Any(a => a.IsSpread) ? MarkupFixes.EndOfAttributes(element) : (element.TypeArguments ?? element.NameSpan).End;
        return new(title, new TextChange(new(at, 0), attribute));
    }

    /// <summary>For an item "o", "o.Id" or "o".</summary>
    private static string? KeyFor(SyntaxNode node, SemanticModel model, CancellationToken cancel)
    {
        if (ItemOf(node, model, cancel) is not var (item, type) || item == "_") return null;
        if (IsSimple(type)) return item;
        var name = Names.FirstOrDefault(name => model.LookupSymbols(node.SpanStart, type as INamespaceOrTypeSymbol, name)
            .Any(member => member is IPropertySymbol { IsStatic: false, GetMethod: not null } or IFieldSymbol { IsStatic: false }));
        return name is null ? null : $"{item}.{name}";
    }

    /// <summary>The "o" in "orders.Select(o => …)", "foreach (var o in orders)" and "from o in orders".</summary>
    private static (string Name, ITypeSymbol Type)? ItemOf(SyntaxNode node, SemanticModel model, CancellationToken cancel)
    {
        foreach (var around in node.Ancestors())
            switch (around)
            {
                case SimpleLambdaExpressionSyntax { Parameter: var item }:
                    return Item(item.Identifier, model.GetDeclaredSymbol(item, cancel)?.Type);
                case ParenthesizedLambdaExpressionSyntax { ParameterList.Parameters: [var item, ..] }:
                    return Item(item.Identifier, model.GetDeclaredSymbol(item, cancel)?.Type);
                case ForEachStatementSyntax each:
                    return Item(each.Identifier, model.GetDeclaredSymbol(each, cancel)?.Type);
                case QueryExpressionSyntax query:
                    // With a second "from" or an "into", the first item isn't unique or isn't there.
                    if (query.Body.Continuation is not null || query.Body.Clauses.Any(c => c is FromClauseSyntax or JoinClauseSyntax)) return null;
                    return Item(query.FromClause.Identifier, ItemTypeOf(model.GetTypeInfo(query.FromClause.Expression, cancel).Type));
                // An element in a list that the function returns belongs to that list.
                case AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax or CollectionExpressionSyntax or InitializerExpressionSyntax { RawKind: (int)SyntaxKind.ArrayInitializerExpression }:
                    return null;
            }
        return null;

        static (string, ITypeSymbol)? Item(SyntaxToken name, ITypeSymbol? type) => type is null ? null : (name.Text, type);
    }

    private static ITypeSymbol? ItemTypeOf(ITypeSymbol? list) => list switch
    {
        IArrayTypeSymbol array => array.ElementType,
        INamedTypeSymbol named => named.AllInterfaces.Prepend(named).FirstOrDefault(i => i is { Name: "IEnumerable", TypeArguments.Length: 1 })?.TypeArguments[0],
        _ => null,
    };

    private static bool IsSimple(ITypeSymbol type) => type.TypeKind == TypeKind.Enum
        || type.SpecialType is SpecialType.System_String or SpecialType.System_Char or (>= SpecialType.System_SByte and <= SpecialType.System_Double);
}
