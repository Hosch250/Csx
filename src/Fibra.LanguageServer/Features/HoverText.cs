using System.Xml.Linq;
using Fibra.Compiler;
using Fibra.LanguageServer.Protocol;
using Fibra.LanguageServer.Workspaces;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.QuickInfo;

namespace Fibra.LanguageServer.Features;

internal static class HoverText
{
    private static readonly SymbolDisplayFormat TypeFormat = SymbolDisplayFormat.MinimallyQualifiedFormat;

    public static async Task<Hover?> GetAsync(Snapshot snapshot, CsxFile file, int position, CancellationToken cancel)
    {
        var document = snapshot.DocumentOf(file);
        if (await document.GetSemanticModelAsync(cancel) is not { } model) return null;

        if (file.ElementNamedAt(position) is { } element && TagSymbols.MethodOf(element, file, model) is { } method)
            return new(new(ForTag(element, method)), file.Text.ToRange(Rename.TagNames(element).First(name => name.Start <= position && position <= name.End)));
        if (file.AttributeNamedAt(position) is var (owner, attribute) && !owner.IsIntrinsic
            && TagSymbols.MethodOf(owner, file, model)?.Parameters.FirstOrDefault(p => p.Name == attribute.Name) is { } prop)
            return new(new(ForProp(prop)), file.Text.ToRange(attribute.NameSpan));

        if (file.ToCode(position) is not { } inCode || QuickInfoService.GetService(document) is not { } service) return null;
        if (await service.GetQuickInfoAsync(document, inCode, cancel) is not { } info || file.Code.ToCopiedSource(info.Span) is not { } span) return null;
        return new(new(string.Join("\n\n", info.Sections.Where(s => s.TaggedParts.Length > 0).Select(ForSection))), file.Text.ToRange(span));
    }

    private static string ForSection(QuickInfoSection section) => section.Kind == QuickInfoSectionKinds.Description
        ? Markdown.Code(Markdown.Join(section.TaggedParts)) : Markdown.Escape(Markdown.Join(section.TaggedParts));

    /// <summary>A component as it's declared: its props are the parameters.</summary>
    private static string ForTag(MarkupElement element, IMethodSymbol method)
    {
        if (element.IsIntrinsic) return Markdown.Code($"<{element.Name}>") + $"\n\nHTML element. Its attributes are in `{method.Parameters[0].Type.ToDisplayString(TypeFormat)}`.";
        var props = method.Parameters.Where(p => p.Name != "key" && p.Name != "__component").Select(p => $"{TypeOf(p)} {p.Name}");
        return WithSummary(Markdown.Code($"Node {element.Name}({string.Join(", ", props)})"), DocumentedType(method.ContainingType));
    }

    /// <summary>A generic component's Create is on a class of its own, and the comment is on the other.</summary>
    private static INamedTypeSymbol DocumentedType(INamedTypeSymbol type) => type.IsStatic
        ? type.ContainingNamespace.GetTypeMembers(type.Name).FirstOrDefault(t => t.IsGenericType) ?? type : type;

    private static string ForProp(IParameterSymbol prop) =>
        Markdown.Code($"(prop) {TypeOf(prop)} {prop.Name}") + (DocumentationOf(DocumentedType(prop.ContainingType))?.Elements("param")
            .FirstOrDefault(p => p.Attribute("name")?.Value == prop.Name) is { } text ? $"\n\n{Markdown.Escape(text.Value.Trim())}" : "");

    private static string WithSummary(string code, ISymbol symbol) =>
        DocumentationOf(symbol)?.Element("summary") is { } summary ? $"{code}\n\n{Markdown.Escape(string.Join(" ", summary.Value.Split('\n').Select(l => l.Trim())).Trim())}" : code;

    private static XElement? DocumentationOf(ISymbol symbol)
    {
        if (symbol.GetDocumentationCommentXml() is not { Length: > 0 } xml) return null;
        try { return XElement.Parse(xml); }
        catch (System.Xml.XmlException) { return null; }
    }

    /// <summary>A prop with a default is an Optional&lt;T&gt; parameter.</summary>
    private static string TypeOf(IParameterSymbol prop) =>
        (prop.Type is INamedTypeSymbol { Name: "Optional", TypeArguments: [var inner] } ? inner : prop.Type).ToDisplayString(TypeFormat);
}
