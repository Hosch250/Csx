using System.Net;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;

namespace Csx.Compiler;

/// <summary>Elements and their children.</summary>
public sealed partial class Parser
{
    private enum ChildrenEnd { CloseTag, AncestorCloseTag, EndOfFile }

    /// <summary>The names of the elements we're inside of, innermost first.</summary>
    private readonly Stack<string> _openElements = new();
    /// <summary>The name in the close tag that was read last.</summary>
    private TextSpan _closeNameSpan;

    private MarkupElement ParseElement()
    {
        var start = _position++; // <
        var name = IsNameStart(Current) ? ParseTagName() : "";
        var nameSpan = name == "" ? new TextSpan(start, 1) : TextSpan.FromBounds(start + 1, _position);
        var typeArguments = name != "" && Current == '<' ? ParseTypeArguments() : null;
        var attributes = new List<MarkupAttribute>();
        var children = new List<IMarkupChild>();

        TextSpan? closeNameSpan = null;
        var hasChildren = ParseAttributes(name, nameSpan, attributes);
        var openTagEnd = _position;
        if (hasChildren)
        {
            _openElements.Push(name);
            if (ParseChildren(children) == ChildrenEnd.CloseTag) closeNameSpan = _closeNameSpan;
            else Report(DiagnosticIds.UnclosedElement, $"The element '<{name}>' is never closed.", start, name.Length + 1);
            _openElements.Pop();
        }
        return new(name, nameSpan, typeArguments, attributes, children, TextSpan.FromBounds(start, _position), openTagEnd, closeNameSpan);
    }

    private string ParseTagName()
    {
        var start = _position;
        ParseIdentifier();
        while (Current == '.' && IsNameStart(At(_position + 1)))
        {
            _position++;
            ParseIdentifier();
        }
        return _source.Substring(start, _position - start);
    }

    /// <summary>Reads "&lt;Order&gt;" up to its matching "&gt;". Null, with nothing read, when there's none.</summary>
    private TextSpan? ParseTypeArguments()
    {
        var start = _position;
        var depth = 0;
        while (true)
        {
            var token = NextToken();
            _position += token.FullSpan.Length;
            if (token.IsKind(SyntaxKind.LessThanToken)) depth++;
            if (token.IsKind(SyntaxKind.GreaterThanToken) && --depth == 0)
            {
                // Without the trivia, which belongs to the tag.
                _position -= token.TrailingTrivia.FullSpan.Length;
                return TextSpan.FromBounds(start, _position);
            }
            if (token.Kind() is SyntaxKind.EndOfFileToken or SyntaxKind.SlashToken or SyntaxKind.EqualsToken
                or SyntaxKind.SemicolonToken or SyntaxKind.OpenBraceToken or SyntaxKind.CloseBraceToken)
            {
                _position = start;
                return null;
            }
        }
    }

    /// <summary>
    /// Reads children up to the close tag. An element that is never closed would swallow the rest of the file, so it
    /// ends at the first line of its text that starts like C# after markup: with ")", "}" or ";".
    /// </summary>
    private ChildrenEnd ParseChildren(List<IMarkupChild> children)
    {
        (int Position, int Children, int Diagnostics, int TextStart)? recovery = null;
        while (true)
        {
            var textStart = _position;
            var childCount = children.Count;
            var diagnosticCount = _diagnostics.Count;
            if (ParseText() is { } codeLike && recovery is null)
                recovery = (codeLike, childCount, diagnosticCount, textStart);
            AddText(children, textStart, _position);

            if (_position >= _source.Length)
            {
                if (recovery is not { } point) return ChildrenEnd.EndOfFile;
                children.RemoveRange(point.Children, children.Count - point.Children);
                _diagnostics.RemoveRange(point.Diagnostics, _diagnostics.Count - point.Diagnostics);
                AddText(children, point.TextStart, point.Position);
                _position = point.Position;
                return ChildrenEnd.EndOfFile;
            }

            if (Current == '{') AddHole(children);
            else if (!IsCloseTag(_position)) children.Add(ParseElement());
            else if (ParseCloseTag() is { } end) return end;
        }
    }

    /// <summary>Reads text and returns the start of its first line that looks like C# after markup, if any.</summary>
    private int? ParseText()
    {
        int? codeLike = null;
        // True when an element inside this one was never closed, and ended here.
        var atLineStart = IsAtLineStart();
        for (; _position < _source.Length && Current != '{'; _position++)
        {
            if (IsMarkupStart(_position) || IsCloseTag(_position)) break;
            if (atLineStart && Current is ')' or '}' or ';') codeLike ??= _position;
            if (Current is '<' or '>' or '}')
                Report(DiagnosticIds.UnescapedCharacter, $"Write {{\"{Current}\"}} to show a '{Current}'.", _position, 1);
            atLineStart = Current == '\n' || (atLineStart && char.IsWhiteSpace(Current));
        }
        return codeLike;
    }

    private bool IsAtLineStart()
    {
        var before = _position - 1;
        while (At(before) is ' ' or '\t') before--;
        return At(before) == '\n';
    }

    private void AddText(List<IMarkupChild> children, int start, int end)
    {
        var text = NormalizeText(_source.Substring(start, end - start));
        if (text.Length > 0) children.Add(new MarkupText(WebUtility.HtmlDecode(text), TextSpan.FromBounds(start, end)));
    }

    private void AddHole(List<IMarkupChild> children)
    {
        // An empty hole, such as {/* a comment */}, renders nothing.
        var hole = ParseHole();
        if (!IsEmpty(hole)) children.Add(hole);
    }

    private MarkupHole ParseHole()
    {
        var start = _position++; // {
        var code = ParseCode(start);
        return new(code, TextSpan.FromBounds(start, _position));
    }

    /// <summary>Null when the tag closes nothing and was skipped.</summary>
    private ChildrenEnd? ParseCloseTag()
    {
        var start = _position;
        var expected = _openElements.Peek();
        _position += 2; // </
        var name = IsNameStart(Current) ? ParseTagName() : "";
        if (name != expected && _openElements.Contains(name))
        {
            _position = start;
            return ChildrenEnd.AncestorCloseTag;
        }

        if (name != expected)
            Report(DiagnosticIds.MismatchedCloseTag, $"'</{name}>' doesn't match '<{expected}>'.", start, _position - start);
        _closeNameSpan = TextSpan.FromBounds(start + 2, _position);
        SkipTrivia();
        if (!TryTake(">")) Report(DiagnosticIds.MalformedTag, "This close tag's '>' is missing.", start, _position - start);
        return ChildrenEnd.CloseTag;
    }

    private void SkipStrayCloseTag()
    {
        var start = _position;
        _position += 2; // </
        if (IsNameStart(Current)) ParseTagName();
        TryTake(">");
        Report(DiagnosticIds.MismatchedCloseTag, "This tag closes nothing.", start, _position - start);
    }

    /// <summary>JSX's rules: lines are trimmed and blank ones dropped, but spaces within a line stay.</summary>
    private static string NormalizeText(string text)
    {
        char[] blank = [' ', '\t', '\r'];
        var lines = text.Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            if (i > 0) lines[i] = lines[i].TrimStart(blank);
            if (i < lines.Length - 1) lines[i] = lines[i].TrimEnd(blank);
        }
        return string.Join(" ", lines.Where(line => line.Length > 0));
    }

    /// <summary>True when the hole has only whitespace and comments.</summary>
    private bool IsEmpty(MarkupHole hole) => hole.Code.Parts.All(part => part is CSharpText &&
        SyntaxFactory.ParseToken(_source.Substring(part.Span.Start, part.Span.Length)).IsKind(SyntaxKind.EndOfFileToken));

    private void ParseIdentifier()
    {
        while (SyntaxFacts.IsIdentifierPartCharacter(Current)) _position++;
    }
}
