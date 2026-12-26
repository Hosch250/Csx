using System.Text;

namespace Fibra.LanguageServer.Formatting;

/// <summary>Output that knows how its last line is indented, which is what the text after it is indented from.</summary>
internal sealed class FormattedText(string newLine, string indentUnit)
{
    private readonly StringBuilder _text = new();
    private int _lineStart;

    public string IndentUnit => indentUnit;

    /// <summary>The whitespace that the current line starts with.</summary>
    public string LineIndent
    {
        get
        {
            var end = _lineStart;
            while (end < _text.Length && _text[end] is ' ' or '\t') end++;
            return _text.ToString(_lineStart, end - _lineStart);
        }
    }

    /// <summary>Whitespace as wide as the current line. Tabs stay tabs, so that it lines up at every tab width.</summary>
    public string IndentToHere => string.Concat(_text.ToString(_lineStart, _text.Length - _lineStart).Select(c => c == '\t' ? '\t' : ' '));

    public bool IsAtLineStart => string.IsNullOrWhiteSpace(_text.ToString(_lineStart, _text.Length - _lineStart));

    public FormattedText Add(string text)
    {
        _text.Append(text);
        if (text.LastIndexOf('\n') is >= 0 and var last) _lineStart = _text.Length - text.Length + last + 1;
        return this;
    }

    public FormattedText AddLine(string indent) => Add(newLine).Add(indent);

    /// <summary>Removes the spaces and tabs at the end, and those of a line that has nothing else.</summary>
    public FormattedText TrimLineEnd()
    {
        while (_text.Length > _lineStart && _text[^1] is ' ' or '\t') _text.Length--;
        return this;
    }

    /// <summary>The last characters of what's before the current line, without the whitespace after them.</summary>
    public string EndOfPreviousLines(int length)
    {
        var end = _lineStart;
        while (end > 0 && char.IsWhiteSpace(_text[end - 1])) end--;
        var start = Math.Max(0, end - length);
        return _text.ToString(start, end - start);
    }

    /// <summary>The indentation of the last line before this one that isn't blank.</summary>
    public string PreviousLineIndent
    {
        get
        {
            var lines = _text.ToString(0, _lineStart).Split('\n');
            var line = lines.Last(l => l.Trim() != "");
            return line[..(line.Length - line.TrimStart(' ', '\t').Length)];
        }
    }

    public override string ToString() => _text.ToString();
}
