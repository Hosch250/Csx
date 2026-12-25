using Microsoft.CodeAnalysis.Text;

namespace Fibra.Compiler;

/// <summary>Markup right after a cast, which is an error: C# would read "(Node)&lt;p/&gt;" as a comparison (spec 3.1).</summary>
public sealed partial class Parser
{
    /// <summary>Reads the element at the current position. Null, with no errors left behind, when it's a comparison.</summary>
    private MarkupElement? ParseCastMarkup(TextSpan cast)
    {
        var kind = CastTracker.Classify(_source.Substring(cast.Start + 1, cast.Length - 2));
        if (kind == CastKind.None) return null;

        var errorCount = _diagnostics.Count;
        var element = ParseElement();
        // "(count) <limit" is fine, so after a plain name only a complete element counts.
        if (kind == CastKind.Possible && _diagnostics.Skip(errorCount).Any(d => d.Id != DiagnosticIds.CastMarkup))
        {
            _diagnostics.RemoveRange(errorCount, _diagnostics.Count - errorCount);
            return null;
        }

        Report(DiagnosticIds.CastMarkup, $"To cast markup, put it in parentheses: {_source.Substring(cast.Start, cast.Length)}({Outline(element)}).",
            cast.Start, element.NameSpan.End - cast.Start);
        return element;
    }

    private static string Outline(MarkupElement element)
    {
        var attributes = element.Attributes.Count > 0 ? " …" : "";
        return element.CloseNameSpan is null ? $"<{element.Name}{attributes}/>" : $"<{element.Name}{attributes}>…</{element.Name}>";
    }
}
