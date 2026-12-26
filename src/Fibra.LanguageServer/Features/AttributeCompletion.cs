using Fibra.Compiler;
using Fibra.LanguageServer.Protocol;
using Microsoft.CodeAnalysis;

namespace Fibra.LanguageServer.Features;

/// <summary>The props of a component, or the attributes of an HTML element, that a tag doesn't have yet.</summary>
internal static class AttributeCompletion
{
    public static async Task<IReadOnlyList<CompletionItem>> GetAsync(
        Completion.Request request, MarkupElement element, MarkupAttribute current, CancellationToken cancel)
    {
        if (await request.Document.GetSemanticModelAsync(cancel) is not { } model) return [];
        if (TagSymbols.MethodOf(element, request.File, model) is not { } method) return [];

        var taken = element.Attributes.Where(a => a != current).Select(a => a.Name).ToHashSet();
        return [.. Attributes(method).Where(a => !taken.Contains(a.Symbol.Name)).DistinctBy(a => a.Symbol.Name)
            .Select(a => Item(request, a.Symbol, a.Type, a.IsRequired, hasValue: current.Value is not null))];
    }

    private static IEnumerable<(ISymbol Symbol, ITypeSymbol Type, bool IsRequired)> Attributes(IMethodSymbol method)
    {
        foreach (var parameter in method.Parameters)
        {
            if (TagSymbols.IsIntrinsicProps(parameter.Type))
            {
                // The props of "Html.div", or a component's [Rest] parameter.
                foreach (var property in TagSymbols.AttributesOf(parameter.Type)) yield return (property, property.Type, false);
            }
            else if (!parameter.IsParams && !TagSymbols.IsRest(parameter)) yield return (parameter, parameter.Type, !parameter.IsOptional);
        }
    }

    private static CompletionItem Item(Completion.Request request, ISymbol symbol, ITypeSymbol type, bool isRequired, bool hasValue)
    {
        type = WithoutOptional(type);
        var plain = type.WithNullableAnnotation(NullableAnnotation.None);
        var value = type.SpecialType == SpecialType.System_String ? "=\"$1\"$0" : IsBool(type) ? "" : "={$1}$0";
        return new(symbol.Name, symbol.Name.StartsWith("on", StringComparison.Ordinal) ? CompletionItemKind.Event : CompletionItemKind.Property)
        {
            Detail = plain.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat) + (isRequired ? " (required)" : ""),
            // Required props first, "key" and the like last.
            SortText = (isRequired ? "1" : symbol.Name is "key" or "children" ? "3" : "2") + symbol.Name,
            InsertTextFormat = InsertTextFormat.Snippet,
            TextEdit = new(request.Name, symbol.Name + (hasValue ? "" : value)),
        };
    }

    /// <summary>A prop with a default is an Optional&lt;T&gt; parameter.</summary>
    private static ITypeSymbol WithoutOptional(ITypeSymbol type) =>
        type is INamedTypeSymbol { Name: "Optional", TypeArguments: [var inner] } ? inner : type;

    private static bool IsBool(ITypeSymbol type) => type.SpecialType == SpecialType.System_Boolean
        || type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T, TypeArguments: [{ SpecialType: SpecialType.System_Boolean }] };
}
