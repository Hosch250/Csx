using System.Net;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Csx.Compiler;

/// <summary>
/// Splits a .csxm file into C# and markup (spec 6.1). C# is read with Roslyn's lexer, so strings and comments that
/// contain markup are left alone.
/// </summary>
public sealed class Parser
{
    private readonly string _source;
    private int _position;

    private Parser(string source) => _source = source;

    public static CodeSyntax Parse(string source) => new Parser(source).ParseCode(inHole: false);

    /// <summary>Reads C# to the end of the file, or to the brace that closes the hole.</summary>
    private CodeSyntax ParseCode(bool inHole)
    {
        var parts = new List<ICodePart>();
        var start = _position;
        var textStart = start;
        var depth = 0;
        var expressionStart = inHole;

        while (true)
        {
            var token = SyntaxFactory.ParseToken(_source, _position);
            var tokenStart = _position + token.LeadingTrivia.FullSpan.Length;
            var closesHole = inHole && depth == 0 && token.IsKind(SyntaxKind.CloseBraceToken);

            if (closesHole || token.IsKind(SyntaxKind.EndOfFileToken))
            {
                if (inHole && !closesHole) throw Error("This '{' is never closed.", start - 1);
                AddText(parts, textStart, tokenStart);
                _position = closesHole ? tokenStart + 1 : tokenStart;
                return new(parts);
            }

            if (expressionStart && IsMarkupStart(tokenStart))
            {
                AddText(parts, textStart, tokenStart);
                _position = tokenStart;
                parts.Add(ParseElement());
                textStart = _position;
                expressionStart = false;
                continue;
            }

            if (token.IsKind(SyntaxKind.OpenBraceToken)) depth++;
            if (token.IsKind(SyntaxKind.CloseBraceToken)) depth--;
            _position += token.FullSpan.Length;
            expressionStart = StartsExpression(token.Kind());
        }
    }

    private void AddText(List<ICodePart> parts, int start, int end)
    {
        if (end > start) parts.Add(new CSharpText(_source[start..end]));
    }

    /// <summary>The tokens of spec 3.1 that put us at the start of an expression.</summary>
    private static bool StartsExpression(SyntaxKind kind) => kind is
        SyntaxKind.OpenParenToken or SyntaxKind.OpenBracketToken or SyntaxKind.CommaToken or SyntaxKind.EqualsToken or
        SyntaxKind.EqualsGreaterThanToken or SyntaxKind.ReturnKeyword or SyntaxKind.QuestionToken or
        SyntaxKind.ColonToken or SyntaxKind.QuestionQuestionToken;

    private bool IsMarkupStart(int position) =>
        At(position) == '<' && (char.IsLetter(At(position + 1)) || At(position + 1) is '_' or '>');

    private ElementSyntax ParseElement()
    {
        var start = _position++; // <
        if (Current == '>') throw Error("Fragments aren't supported yet.", start);
        var name = ParseTagName();
        if (Current == '<') throw Error("Type arguments on a tag aren't supported yet.");

        var attributes = new List<AttributeSyntax>();
        while (true)
        {
            SkipWhitespace();
            if (TryTake("/>")) return new(name, attributes, []);
            if (TryTake(">")) break;
            if (_position >= _source.Length) throw Error($"The tag '<{name}' is never closed.", start);

            var attributeStart = _position;
            var attribute = ParseAttribute();
            if (attributes.Any(a => a.Name == attribute.Name))
                throw Error($"The attribute '{attribute.Name}' is set twice.", attributeStart);
            attributes.Add(attribute);
        }

        return new(name, attributes, ParseChildren(name, start));
    }

    private AttributeSyntax ParseAttribute()
    {
        if (Current == '{') throw Error("Spread attributes aren't supported yet.");
        var name = ParseIdentifier("an attribute name");
        if (Current == '-') throw Error("Attribute names with '-' aren't supported yet.");
        SkipWhitespace();
        if (!TryTake("=")) return new(name, null);
        SkipWhitespace();

        if (Current is '"' or '\'')
        {
            var end = _source.IndexOf(Current, _position + 1);
            if (end < 0) throw Error("This attribute's closing quote is missing.");
            var text = _source[(_position + 1)..end];
            _position = end + 1;
            return new(name, new TextSyntax(WebUtility.HtmlDecode(text)));
        }

        var valueStart = _position;
        if (!TryTake("{")) throw Error("Expected a quoted string or '{'.");
        var hole = new HoleSyntax(ParseCode(inHole: true));
        if (IsEmpty(hole)) throw Error($"The attribute '{name}' has no value.", valueStart);
        return new(name, hole);
    }

    private List<IChildSyntax> ParseChildren(string parent, int parentStart)
    {
        var children = new List<IChildSyntax>();
        while (true)
        {
            if (ParseText() is { Length: > 0 } text) children.Add(new TextSyntax(text));
            if (_position >= _source.Length) throw Error($"The element '<{parent}>' is never closed.", parentStart);

            if (TryParseCloseTag(parent)) return children;
            if (TryTake("{"))
            {
                // An empty hole, such as {/* a comment */}, renders nothing.
                var hole = new HoleSyntax(ParseCode(inHole: true));
                if (!IsEmpty(hole)) children.Add(hole);
            }
            else if (IsMarkupStart(_position)) children.Add(ParseElement());
            else throw Error("Write {\"<\"} to show a '<'.");
        }
    }

    private string ParseText()
    {
        var start = _position;
        while (_position < _source.Length && Current is not ('<' or '{'))
        {
            if (Current is '>' or '}') throw Error($"Write {{\"{Current}\"}} to show a '{Current}'.");
            _position++;
        }
        return WebUtility.HtmlDecode(NormalizeText(_source[start.._position]));
    }

    private bool TryParseCloseTag(string expected)
    {
        var start = _position;
        if (!TryTake("</")) return false;
        var name = Current == '>' ? "" : ParseTagName();
        if (name != expected) throw Error($"'</{name}>' doesn't match '<{expected}>'.", start);
        SkipWhitespace();
        if (!TryTake(">")) throw Error("Expected '>'.");
        return true;
    }

    /// <summary>JSX's rules: lines are trimmed and blank ones dropped, but spaces within a line stay.</summary>
    private static string NormalizeText(string text)
    {
        char[] blank = [' ', '\t'];
        var lines = text.ReplaceLineEndings("\n").Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            if (i > 0) lines[i] = lines[i].TrimStart(blank);
            if (i < lines.Length - 1) lines[i] = lines[i].TrimEnd(blank);
        }
        return string.Join(' ', lines.Where(line => line.Length > 0));
    }

    /// <summary>True when the hole has only whitespace and comments.</summary>
    private static bool IsEmpty(HoleSyntax hole) => hole.Code.Parts.All(part =>
        part is CSharpText code && SyntaxFactory.ParseToken(code.Text).IsKind(SyntaxKind.EndOfFileToken));

    private string ParseTagName()
    {
        var name = ParseIdentifier("a tag name");
        while (TryTake(".")) name += "." + ParseIdentifier("a name");
        return name;
    }

    private string ParseIdentifier(string expected)
    {
        var start = _position;
        if (!SyntaxFacts.IsIdentifierStartCharacter(Current)) throw Error($"Expected {expected}.");
        while (SyntaxFacts.IsIdentifierPartCharacter(Current)) _position++;
        return _source[start.._position];
    }

    private char Current => At(_position);
    private char At(int position) => position < _source.Length ? _source[position] : '\0';
    private void SkipWhitespace() { while (char.IsWhiteSpace(Current)) _position++; }

    private bool TryTake(string text)
    {
        if (string.CompareOrdinal(_source, _position, text, 0, text.Length) != 0) return false;
        _position += text.Length;
        return true;
    }

    private CsxSyntaxException Error(string message, int? at = null)
    {
        var before = _source[..(at ?? _position)];
        return new(message, before.Count(c => c == '\n') + 1, before.Length - before.LastIndexOf('\n'));
    }
}
