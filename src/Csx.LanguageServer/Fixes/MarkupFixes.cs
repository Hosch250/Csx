using System.Text.RegularExpressions;
using Csx.CodeFixes;
using Csx.Compiler;
using Microsoft.CodeAnalysis.Text;

namespace Csx.LanguageServer;

/// <summary>Fixes for what the lowering reports.</summary>
internal static partial class MarkupFixes
{
    public static TextFix? For(CsxDiagnostic error, CsxFile file, CsxProject project) => error switch
    {
        { Replacement: { } name } => new($"Change to '{name}'", new TextChange(error.Span, name)),
        { Id: DiagnosticIds.NotAFunction } => PassAsProp(file, error.Span),
        // What C# says about "(Node)<p/>", and the parser about the close tag in "(Node)<p></p>".
        { Id: "CS1525" or DiagnosticIds.MismatchedCloseTag } => Parenthesize(file, project, error.Span),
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

    /// <summary>"(Node)&lt;p/&gt;" is a comparison to C# (spec 3.1).</summary>
    /// <param name="error">Null comes back when it isn't about such a cast.</param>
    public static TextFix? Parenthesize(CsxFile file, CsxProject project, TextSpan error)
    {
        var source = file.Text.ToString();
        foreach (Match cast in Cast().Matches(source))
        {
            var start = cast.Index + cast.Length;
            var changed = file.WithText(SourceText.From(source.Insert(start, "(")), project.OptionsFor(file.Path));
            if (changed.Elements.FirstOrDefault(e => e.Span.Start == start + 1) is not { } element) continue;
            var end = element.Span.End - 1;
            if (error.IntersectsWith(TextSpan.FromBounds(cast.Index, end)))
                return new("Put the markup in parentheses", new TextChange(new(start, 0), "("), new TextChange(new(end, 0), ")"));
        }
        return null;
    }

    /// <summary>Where another attribute can be added, also after a spread.</summary>
    public static int EndOfAttributes(MarkupElement element) => element.Attributes switch
    {
        [] => (element.TypeArguments ?? element.NameSpan).End,
        [.., { IsSpread: false, Value: null } last] => last.NameSpan.End,
        [.., var last] => last.Value!.Span.End,
    };

    [GeneratedRegex(@"\([\w.]+\??\)\s*(?=<[\w>])")]
    private static partial Regex Cast();
}
