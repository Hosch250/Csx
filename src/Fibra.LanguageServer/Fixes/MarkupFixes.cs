using Fibra.CodeFixes;
using Fibra.Compiler;
using Fibra.LanguageServer.Workspaces;
using Microsoft.CodeAnalysis.Text;

namespace Fibra.LanguageServer.Fixes;

/// <summary>Fixes for what the lowering reports.</summary>
internal static class MarkupFixes
{
    public static TextFix? For(CsxDiagnostic error, CsxFile file) => error switch
    {
        { Replacement: { } name } => new($"Change to '{name}'", new TextChange(error.Span, name)),
        { Id: DiagnosticIds.NotAFunction } => PassAsProp(file, error.Span),
        { Id: DiagnosticIds.CastMarkup } => Parenthesize(file, error.Span),
        _ => null,
    };

    /// <summary>"&lt;List&gt;{render}&lt;/List&gt;" becomes "&lt;List children={render}/&gt;". Only a function can be passed so, not text or markup.</summary>
    private static TextFix? PassAsProp(CsxFile file, TextSpan content)
    {
        if (file.Elements.FirstOrDefault(e => e.Children is [MarkupHole only] && only.Span == content) is not { } element) return null;
        if (element.Children is not [MarkupHole { Code.Parts: [CSharpText] }]) return null;
        return new("Pass it as 'children'",
            new TextChange(new(EndOfAttributes(element), 0), $" children={file.Text.ToString(content)}"),
            new TextChange(TextSpan.FromBounds(element.OpenTagEnd - 1, element.Span.End), "/>"));
    }

    /// <summary>"(Node)&lt;p/&gt;" becomes "(Node)(&lt;p/&gt;)".</summary>
    /// <param name="error">From the cast to the element's name.</param>
    private static TextFix? Parenthesize(CsxFile file, TextSpan error) =>
        file.Elements.FirstOrDefault(e => e.NameSpan.End == error.End) is { } element
            ? new("Put the markup in parentheses", new TextChange(new(element.Span.Start, 0), "("), new TextChange(new(element.Span.End, 0), ")"))
            : null;

    /// <summary>Where another attribute can be added, also after a spread.</summary>
    public static int EndOfAttributes(MarkupElement element) => element.Attributes switch
    {
        [] => (element.TypeArguments ?? element.NameSpan).End,
        [.., { IsSpread: false, Value: null } last] => last.NameSpan.End,
        [.., var last] => last.Value!.Span.End,
    };
}
