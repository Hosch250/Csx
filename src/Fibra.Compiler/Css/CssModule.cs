using System.Text;

namespace Fibra.Compiler.Css;

/// <summary>A class name where a selector uses it, without the dot.</summary>
/// <param name="Name">With its escapes resolved.</param>
public sealed record CssClass(string Name, int Start, int Length);

/// <summary>
/// The class names of a .module.css file (spec 5.12). It only tells selectors from the rest, so CSS that is newer than
/// this code goes through unchanged. Fibra.Build compiles this file too: what it writes must match the generated constants.
/// </summary>
public sealed class CssModule
{
    private const string Global = ":global";

    /// <summary>The only at-rules with selectors. In others a dot means something else, such as in "@layer base.reset".</summary>
    private static readonly string[] AtRulesWithSelectors = ["scope", "supports"];

    private readonly string _css;
    private readonly List<CssClass> _classes = [];
    private readonly List<int> _bareGlobals = [];

    /// <summary>What ":global(…)" leaves out: its start and its closing parenthesis. In order, like the classes.</summary>
    private readonly List<(int Start, int Length)> _removed = [];

    /// <summary>In the order of the file. A name is there as often as it's used.</summary>
    public IReadOnlyList<CssClass> Classes => _classes;

    /// <summary>Where a ":global" has no parentheses. Browsers would drop the whole rule.</summary>
    public IReadOnlyList<int> BareGlobals => _bareGlobals;

    public CssModule(string css)
    {
        _css = css;
        for (var start = 0; start < css.Length;)
        {
            var end = EndOfPrelude(start);
            if (end < css.Length && css[end] == '{' && HasSelectors(start)) ReadSelectors(start, end);
            start = end + 1;
        }
    }

    /// <summary>The CSS with the suffix after each class name, except in ":global(…)".</summary>
    public string AddSuffix(string suffix)
    {
        var edits = _classes.Select(c => (Start: c.Start + c.Length, Length: 0, Text: suffix))
            .Concat(_removed.Select(r => (r.Start, r.Length, Text: "")))
            .OrderBy(edit => edit.Start);
        var result = new StringBuilder();
        var position = 0;
        foreach (var (start, length, text) in edits)
        {
            result.Append(_css, position, start - position).Append(text);
            position = start + length;
        }
        return result.Append(_css, position, _css.Length - position).ToString();
    }

    /// <summary>The "{" after a selector or at-rule, or the ";" or "}" after a declaration.</summary>
    private int EndOfPrelude(int start)
    {
        // The value of a custom property can have braces of its own.
        var isCustomProperty = CssTokens.StartsWith(_css, CssTokens.SkipSpace(_css, start), "--");
        var depth = 0;
        var i = start;
        for (; i < _css.Length; i = CssTokens.End(_css, i))
        {
            var c = _css[i];
            if (depth == 0 && (c is ';' or '}' || c == '{' && !isCustomProperty)) break;
            if (c is '(' or '[' or '{') depth++;
            else if (c is ')' or ']' or '}' && depth > 0) depth--;
        }
        return i;
    }

    private bool HasSelectors(int start)
    {
        start = CssTokens.SkipSpace(_css, start);
        if (_css[start] != '@') return true;
        var name = _css.Substring(start + 1, CssTokens.End(_css, start + 1) - start - 1);
        return AtRulesWithSelectors.Contains(name, StringComparer.OrdinalIgnoreCase);
    }

    private void ReadSelectors(int start, int end)
    {
        for (var i = start; i < end;)
        {
            if (_css[i] == '.' && CssTokens.IsNameStart(_css, i + 1))
            {
                var nameEnd = CssTokens.EndOfName(_css, i + 1);
                _classes.Add(new(CssTokens.Unescape(_css.Substring(i + 1, nameEnd - i - 1)), i + 1, nameEnd - i - 1));
                i = nameEnd;
            }
            else if (IsGlobal(i)) i = ReadGlobal(i);
            else i = CssTokens.End(_css, i);
        }
    }

    private bool IsGlobal(int i) =>
        CssTokens.StartsWith(_css, i, Global) && CssTokens.EndOfName(_css, i + 1) == i + Global.Length;

    /// <summary>Returns where it ends.</summary>
    private int ReadGlobal(int start)
    {
        var open = start + Global.Length;
        if (!CssTokens.StartsWith(_css, open, "("))
        {
            _bareGlobals.Add(start);
            return open;
        }
        var close = CssTokens.ClosingParenthesis(_css, open);
        _removed.Add((start, Global.Length + 1));
        if (close < _css.Length) _removed.Add((close, 1));
        return Math.Min(close + 1, _css.Length);
    }
}
