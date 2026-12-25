using Csx.CodeFixes;
using Csx.Compiler;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace Csx.LanguageServer;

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

    /// <summary>For "orders.Select(o => …)", "o.Id" or "o".</summary>
    private static string? KeyFor(SyntaxNode node, SemanticModel model, CancellationToken cancel)
    {
        // An element in a list that the function returns belongs to that list.
        var function = node.Ancestors().FirstOrDefault(n => n is AnonymousFunctionExpressionSyntax or CollectionExpressionSyntax or InitializerExpressionSyntax { RawKind: (int)SyntaxKind.ArrayInitializerExpression });
        var item = function switch
        {
            SimpleLambdaExpressionSyntax simple => simple.Parameter,
            ParenthesizedLambdaExpressionSyntax { ParameterList.Parameters: [var first, ..] } => first,
            _ => null,
        };
        if (item is null || item.Identifier.Text == "_" || model.GetDeclaredSymbol(item, cancel) is not { Type: var type }) return null;
        if (IsSimple(type)) return item.Identifier.Text;
        var name = Names.FirstOrDefault(name => model.LookupSymbols(node.SpanStart, type as INamespaceOrTypeSymbol, name)
            .Any(member => member is IPropertySymbol { IsStatic: false, GetMethod: not null } or IFieldSymbol { IsStatic: false }));
        return name is null ? null : $"{item.Identifier.Text}.{name}";
    }

    private static bool IsSimple(ITypeSymbol type) => type.TypeKind == TypeKind.Enum
        || type.SpecialType is SpecialType.System_String or SpecialType.System_Char or (>= SpecialType.System_SByte and <= SpecialType.System_Double);
}
