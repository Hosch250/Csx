using System.Globalization;

namespace Fibra.LanguageServer.Features.Emmet;

/// <summary>Reads Emmet abbreviations: "ul.list>li.item$*3>a[href=#]{Item $}".</summary>
internal sealed class EmmetParser
{
    private readonly string _text;
    private int _position;

    private EmmetParser(string text) => _text = text;

    /// <summary>A group with what's in the abbreviation, or null if it isn't one.</summary>
    public static EmmetNode? Parse(string text)
    {
        var parser = new EmmetParser(text);
        var root = new EmmetNode(null, IsGroup: true, Parent: null);
        return parser.ReadItems(root) && parser._position == text.Length ? root : null;
    }

    private char Current => _position < _text.Length ? _text[_position] : '\0';

    private bool Take(char c)
    {
        if (Current != c) return false;
        _position++;
        return true;
    }

    /// <summary>Until the end or a ")". The methods return false for a mistake.</summary>
    private bool ReadItems(EmmetNode root)
    {
        var parent = root;
        while (true)
        {
            if (ReadItem(parent) is not { } item) return false;
            parent.Children.Add(item);
            if (Take('>'))
            {
                if (item.IsGroup) return false;
                parent = item;
            }
            else if (Current == '^')
            {
                while (Take('^')) parent = parent == root ? root : parent.Parent!;
            }
            else if (!Take('+')) return true;
        }
    }

    private EmmetNode? ReadItem(EmmetNode parent)
    {
        EmmetNode item;
        if (Take('('))
        {
            item = new(null, IsGroup: true, parent);
            if (!ReadItems(item) || !Take(')')) return null;
        }
        else
        {
            var start = _position;
            var name = ReadName();
            item = new(name == "" ? null : name, IsGroup: false, parent);
            if (!ReadDetails(item) || _position == start) return null;
        }
        if (!Take('*')) return item;
        var digits = ReadWhile(char.IsAsciiDigit);
        if (!int.TryParse(digits, CultureInfo.InvariantCulture, out var count) || count == 0) return null;
        item.Repeat = count;
        // "li*3{Item $}" is the same as "li{Item $}*3".
        return item.IsGroup || ReadDetails(item) ? item : null;
    }

    /// <summary>".class", "#id", "[attributes]" and "{text}", in any order.</summary>
    private bool ReadDetails(EmmetNode item)
    {
        while (true)
        {
            if (Take('.'))
            {
                if (ReadName() is not (not "" and var name)) return false;
                item.Classes.Add(name);
            }
            else if (Take('#'))
            {
                if (ReadName() is not (not "" and var id)) return false;
                item.Attributes.Add(new("id", id));
            }
            else if (Current == '[')
            {
                if (!ReadAttributes(item)) return false;
            }
            else if (Current == '{')
            {
                if (item.Text is not null || ReadBraces() is not { } text) return false;
                item.Text = text[1..^1];
            }
            else return true;
        }
    }

    private bool ReadAttributes(EmmetNode item)
    {
        Take('[');
        while (true)
        {
            while (Take(' ')) { }
            if (Take(']')) return true;
            var name = ReadWhile(c => char.IsLetterOrDigit(c) || c is '-' or '_' or ':');
            if (name == "") return false;
            string? value = null;
            if (Take('=') && (value = ReadValue()) is null) return false;
            item.Attributes.Add(new(name, value));
        }
    }

    private string? ReadValue()
    {
        if (Current == '{') return ReadBraces();
        if (Current is not ('"' or '\'')) return ReadWhile(c => c is not (' ' or ']' or '\0'));
        var quote = Current;
        var end = _text.IndexOf(quote, _position + 1);
        if (end < 0) return null;
        var value = _text[(_position + 1)..end];
        _position = end + 1;
        return value;
    }

    /// <summary>With the braces.</summary>
    private string? ReadBraces()
    {
        var start = _position;
        var depth = 0;
        while (_position < _text.Length)
        {
            if (Current == '{') depth++;
            else if (Current == '}') depth--;
            _position++;
            if (depth == 0) return _text[start.._position];
        }
        return null;
    }

    /// <summary>With "$" for a number, "@" after it for where to start.</summary>
    private string ReadName() => ReadWhile(c => char.IsLetterOrDigit(c) || c is '-' or '_' or '$' or '@');

    private string ReadWhile(Func<char, bool> isPart)
    {
        var start = _position;
        while (_position < _text.Length && isPart(_text[_position])) _position++;
        return _text[start.._position];
    }
}
