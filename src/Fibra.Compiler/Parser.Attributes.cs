using System.Net;
using Microsoft.CodeAnalysis.Text;

namespace Fibra.Compiler;

/// <summary>What's inside an open tag, after its name.</summary>
public sealed partial class Parser
{
    /// <summary>Reads up to the end of the open tag. Returns whether children follow.</summary>
    private bool ParseAttributes(string element, TextSpan nameSpan, List<MarkupAttribute> attributes)
    {
        while (true)
        {
            SkipTrivia();
            if (TryTake("/>")) return false;
            if (TryTake(">")) return true;
            if (Current is '\0' or '<' or ')' or ']' or '}' or ';' or ',')
            {
                // Half-typed, such as "<Gree" before the next line of code. End the element here, or at its close tag.
                Report(DiagnosticIds.MalformedTag, $"The tag '<{element}' has no '>'.", nameSpan.Start, nameSpan.Length);
                return IsCloseTag(_position) && string.CompareOrdinal(_source, _position + 2, element, 0, element.Length) == 0;
            }

            if (Current == '{') AddSpread(attributes);
            else if (IsNameStart(Current)) AddAttribute(attributes);
            else
            {
                Report(DiagnosticIds.MalformedTag, $"'{Current}' can't be here.", _position, 1);
                _position++;
            }
        }
    }

    private void AddSpread(List<MarkupAttribute> attributes)
    {
        var start = _position++; // {
        SkipTrivia();
        if (!TryTake("..."))
            Report(DiagnosticIds.BadAttribute, "Expected '{...props}' or 'name={value}'.", start, 1);
        var hole = new MarkupHole(ParseCode(start), TextSpan.FromBounds(start, _position));
        if (!IsEmpty(hole)) attributes.Add(new("", new(start, 1), hole, IsSpread: true));
    }

    private void AddAttribute(List<MarkupAttribute> attributes)
    {
        var start = _position;
        ParseIdentifier();
        while (Current == '-')
        {
            _position++;
            ParseIdentifier();
        }
        var nameSpan = TextSpan.FromBounds(start, _position);
        var name = _source.Substring(start, nameSpan.Length);

        var isDuplicate = attributes.Any(a => a.Name == name);
        if (isDuplicate)
            Report(DiagnosticIds.DuplicateAttribute, $"The attribute '{name}' is set twice.", start, name.Length);

        SkipTrivia();
        IMarkupChild? value = null;
        if (TryTake("=") && (value = ParseAttributeValue()) is null)
        {
            Report(DiagnosticIds.BadAttribute, $"The attribute '{name}' needs a quoted string or a value in braces.", start, name.Length);
            // In "title=5", skip the 5.
            while (char.IsLetterOrDigit(Current)) _position++;
        }
        else if (!isDuplicate)
            attributes.Add(new(name, nameSpan, value));
    }

    /// <summary>Null when there's no value.</summary>
    private IMarkupChild? ParseAttributeValue()
    {
        SkipTrivia();
        if (Current is '"' or '\'') return ParseQuotedText();
        if (Current != '{') return null;
        var hole = ParseHole();
        return IsEmpty(hole) ? null : hole;
    }

    private MarkupText ParseQuotedText()
    {
        var start = _position;
        var end = FindClosingQuote();
        if (end is null)
        {
            Report(DiagnosticIds.BadAttribute, "This attribute's closing quote is missing.", start, 1);
            while (Current is not ('\0' or '\n' or '>')) _position++;
            if (At(_position - 1) == '/' && Current == '>') _position--;
        }
        else _position = end.Value + 1;

        var text = _source.Substring(start + 1, (end ?? _position) - start - 1);
        return new(WebUtility.HtmlDecode(text), TextSpan.FromBounds(start, _position));
    }

    /// <summary>
    /// Attribute strings may span lines. But when the text up to the next quote does, and what follows that quote can't
    /// follow a value, the quote opens some later attribute's value and ours is missing.
    /// </summary>
    private int? FindClosingQuote()
    {
        var end = _source.IndexOf(Current, _position + 1);
        if (end < 0) return null;
        var spansLines = _source.IndexOf('\n', _position, end - _position) >= 0;
        var next = At(end + 1);
        return spansLines && !char.IsWhiteSpace(next) && next is not ('/' or '>' or '{') ? null : end;
    }

    /// <summary>Skips whitespace and comments.</summary>
    private void SkipTrivia()
    {
        while (true)
        {
            while (char.IsWhiteSpace(Current)) _position++;
            var isBlock = Current == '/' && At(_position + 1) == '*';
            if (!isBlock && !(Current == '/' && At(_position + 1) == '/')) return;
            var end = _source.IndexOf(isBlock ? "*/" : "\n", _position + 2, StringComparison.Ordinal);
            _position = end < 0 ? _source.Length : end + (isBlock ? 2 : 1);
        }
    }
}
