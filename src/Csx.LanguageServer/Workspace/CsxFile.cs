using Csx.Compiler;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace Csx.LanguageServer;

/// <summary>A .csxm file, and the C# document that stands for it in the Roslyn solution.</summary>
/// <param name="Id">The C# document's.</param>
internal sealed record CsxFile(string Path, DocumentId Id, SourceText Text, LoweringResult Lowered)
{
    public MappedText Code => Lowered.Text;

    /// <summary>Every element in the file, outer ones before the ones inside them.</summary>
    public IEnumerable<MarkupElement> Elements => ElementsIn(Lowered.Syntax);

    private static IEnumerable<MarkupElement> ElementsIn(CodeSyntax code) => code.Parts.OfType<MarkupElement>().SelectMany(ElementsIn);

    private static IEnumerable<MarkupElement> ElementsIn(MarkupElement element) => element.Attributes.Select(a => a.Value)
        .Concat(element.Children)
        .SelectMany(child => child switch
        {
            MarkupElement nested => ElementsIn(nested),
            MarkupHole hole => ElementsIn(hole.Code),
            _ => [],
        })
        .Prepend(element);

    /// <summary>The element whose open or close tag has its name here.</summary>
    public MarkupElement? ElementNamedAt(int position) => Elements.FirstOrDefault(e =>
        e.Name != "" && (Touches(e.NameSpan, position) || (e.CloseNameSpan is { } close && Touches(close, position))));

    public (MarkupElement Element, MarkupAttribute Attribute)? AttributeNamedAt(int position)
    {
        foreach (var element in Elements)
            foreach (var attribute in element.Attributes)
                if (!attribute.IsSpread && Touches(attribute.NameSpan, position)) return (element, attribute);
        return null;
    }

    /// <summary>
    /// Where a .csxm position is in the C# code. A component's props are copied to several places, and the last is the
    /// one where its body can see them.
    /// </summary>
    public int? ToCode(int position)
    {
        var found = Code.FromSource(position).ToList();
        return found.Count == 0 ? null : found[^1];
    }

    /// <summary>As if the file had this text. For completion, which needs a name where there's none yet.</summary>
    public CsxFile WithText(SourceText text, LoweringOptions options) =>
        this with { Text = text, Lowered = Lowering.Lower(text.ToString(), options) };

    /// <summary>A caret at either end of a name is on it.</summary>
    private static bool Touches(TextSpan span, int position) => span.Start <= position && position <= span.End;
}
