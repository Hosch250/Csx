using Fibra.Compiler;
using Microsoft.CodeAnalysis.Text;

namespace Fibra.LanguageServer;

/// <summary>
/// Writes a file with the markup indented: children one step deeper than their element, and attributes on lines of their
/// own below the first attribute, or one step deeper when that's on a new line too.
/// </summary>
internal sealed class MarkupFormatter(string source, CSharpFormatter csharp)
{
    private readonly FormattedText _output = csharp.CreateOutput();

    public string Format(CodeSyntax file)
    {
        AddCode(csharp.FormatFile(source, file), file);
        return _output.ToString();
    }

    /// <summary>Adds formatted C#, with the elements where their placeholders are.</summary>
    private void AddCode(string code, CodeSyntax syntax)
    {
        var position = 0;
        var index = 0;
        string? closingIndent = null;
        foreach (var element in syntax.Parts.OfType<MarkupElement>())
        {
            var placeholder = CSharpFormatter.Placeholder(index++);
            var end = code.IndexOf(placeholder, position, StringComparison.Ordinal);
            AddCSharp(code[position..end], closingIndent);
            position = end + placeholder.Length;
            closingIndent = IndentWrapped(isInParentheses: code[position..].TrimStart().StartsWith(')'));
            AddElement(element);
        }
        AddCSharp(code[position..], closingIndent);
    }

    /// <param name="closingIndent">For a ")" that starts the next line, when it closes a "(" before markup.</param>
    private void AddCSharp(string code, string? closingIndent)
    {
        var rest = code.TrimStart();
        if (closingIndent is not null && rest.StartsWith(')') && code[..^rest.Length].Contains('\n')) _output.AddLine(closingIndent).Add(rest);
        else _output.Add(code);
    }

    /// <summary>
    /// Roslyn leaves an expression on a line of its own where it is. This indents markup after "(" or "=>". Returns the
    /// indentation that the ")" needs then.
    /// </summary>
    private string? IndentWrapped(bool isInParentheses)
    {
        if (!_output.IsAtLineStart) return null;
        var before = _output.EndOfPreviousLines(2);
        var isWrapped = isInParentheses && before.EndsWith('(');
        if (!isWrapped && before != "=>") return null;
        var indent = _output.PreviousLineIndent;
        _output.TrimLineEnd().Add(indent + _output.IndentUnit);
        return isWrapped ? indent : null;
    }

    private void AddElement(MarkupElement element)
    {
        var indent = _output.LineIndent;
        var nameEnd = element.TypeArguments?.End ?? element.NameSpan.End;
        _output.Add(Source(element.Span.Start, nameEnd));
        AddAttributes(element, nameEnd, indent);
        if (element.CloseNameSpan is not { } closeName) return;

        var childrenEnd = closeName.Start - 2;
        AddChildren(element, childrenEnd, indent);
        _output.Add(Source(childrenEnd, closeName.End) + ">");
    }

    private void AddAttributes(MarkupElement element, int position, string elementIndent)
    {
        var indent = elementIndent + _output.IndentUnit;
        foreach (var attribute in element.Attributes)
        {
            var isFirst = attribute == element.Attributes[0];
            var isOnNewLine = AddGap(position, attribute.NameSpan.Start, indent, " ");
            if (isFirst && !isOnNewLine) indent = _output.IndentToHere;

            if (!attribute.IsSpread) _output.Add(Source(attribute.NameSpan.Start, attribute.NameSpan.End));
            position = attribute.NameSpan.End;
            if (attribute.Value is not { } value) continue;
            if (!attribute.IsSpread) AddTight(position, value.Span.Start);
            if (value is MarkupHole hole) AddHole(hole);
            else _output.Add(Source(value.Span.Start, value.Span.End));
            position = value.Span.End;
        }

        var end = source[element.OpenTagEnd - 2] == '/' && element.CloseNameSpan is null ? "/>" : ">";
        var endStart = element.OpenTagEnd - end.Length;
        // "<p/>" and "<p />" are both fine.
        AddGap(position, endStart, elementIndent, end == "/>" && endStart > position ? " " : "");
        _output.Add(end);
    }

    /// <summary>Adds the whitespace between two parts of a tag. Returns whether it has a line break.</summary>
    private bool AddGap(int start, int end, string indent, string sameLine)
    {
        var gap = Source(start, end);
        var hasLineBreak = gap.Contains('\n');
        if (gap.Trim() != "") AddLines(gap, indent, indent);
        else if (hasLineBreak) _output.AddLine(indent);
        else _output.Add(sameLine);
        return hasLineBreak;
    }

    /// <summary>Adds what's between two positions without the whitespace, unless it has a comment.</summary>
    private void AddTight(int start, int end)
    {
        var gap = Source(start, end);
        _output.Add(gap.Contains('/') ? gap : string.Concat(gap.Where(c => !char.IsWhiteSpace(c))));
    }

    private void AddChildren(MarkupElement element, int end, string elementIndent)
    {
        var indent = elementIndent + _output.IndentUnit;
        var position = element.OpenTagEnd;
        foreach (var child in element.Children)
        {
            // Text, and what the tree leaves out: blank lines, and holes with only a comment.
            AddLines(Source(position, child.Span.Start), indent, indent);
            position = child.Span.End;
            if (child is MarkupElement nested) AddElement(nested);
            else if (child is MarkupHole hole) AddHole(hole);
            else AddLines(Source(child.Span.Start, position), indent, position == end ? elementIndent : indent);
        }
        AddLines(Source(position, end), indent, elementIndent);
    }

    /// <summary>
    /// Adds text with its lines indented. JSX's rules ignore spaces at both ends of a line, but not those within one.
    /// </summary>
    /// <param name="lastIndent">For the last line, if there's nothing on it yet.</param>
    private void AddLines(string text, string indent, string lastIndent)
    {
        var lines = text.Split('\n');
        _output.Add(lines[0].TrimEnd('\r'));
        // The lines of a comment keep their places relative to its first line.
        var commentIndent = "";
        var isInComment = false;
        for (var i = 1; i < lines.Length; i++)
        {
            isInComment = IsInComment(isInComment, lines[i - 1]);
            var line = lines[i].TrimEnd('\r');
            var content = line.TrimStart(' ', '\t');
            var ownIndent = line[..^content.Length];
            if (!isInComment) commentIndent = ownIndent;

            _output.TrimLineEnd();
            if (content == "") _output.AddLine(i == lines.Length - 1 ? lastIndent : "");
            else _output.AddLine(indent + (isInComment && ownIndent.StartsWith(commentIndent, StringComparison.Ordinal) ? ownIndent[commentIndent.Length..] : "")).Add(content);
        }
    }

    private static bool IsInComment(bool wasInComment, string line) =>
        line.LastIndexOf("/*", StringComparison.Ordinal) is var start && line.LastIndexOf("*/", StringComparison.Ordinal) is var end
        && (start == end ? wasInComment : start > end);

    /// <summary>"{ x }" becomes "{x}". A hole whose code starts on a new line keeps that.</summary>
    private void AddHole(MarkupHole hole)
    {
        var codeStart = hole.Code.Parts[0].Span.Start;
        var codeEnd = hole.Code.Parts[^1].Span.End;
        AddTight(hole.Span.Start, codeStart);

        var indent = _output.LineIndent;
        var sourceIndent = IndentOfLineAt(hole.Span.Start);
        var isOnNewLine = LeadingSpace(Source(codeStart, codeEnd)).Contains('\n');
        if (isOnNewLine) _output.AddLine(indent + _output.IndentUnit);

        var code = csharp.FormatHole(source, hole.Code, sourceIndent, _output.LineIndent);
        AddCode(code, hole.Code);
        if (isOnNewLine || CSharpFormatter.EndsWithLineComment(code)) _output.AddLine(indent);
        _output.Add("}");
    }

    private string IndentOfLineAt(int position)
    {
        var start = position == 0 ? 0 : source.LastIndexOf('\n', position - 1) + 1;
        return new([.. source.Skip(start).TakeWhile(c => c is ' ' or '\t')]);
    }

    private static string LeadingSpace(string text) => text[..^text.TrimStart().Length];

    private string Source(int start, int end) => source[start..end];
}
