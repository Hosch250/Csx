using System.Globalization;
using System.Text;

namespace Fibra.Compiler;

/// <summary>As much of CSS's syntax as it takes to find names: what is a comment, a string, a URL or a name.</summary>
internal static class CssTokens
{
    /// <summary>Where the token at a position ends. Most tokens other than names, strings, URLs and comments are one character.</summary>
    public static int End(string css, int i)
    {
        if (i >= css.Length) return css.Length;
        if (StartsWith(css, i, "/*")) return EndOfComment(css, i);
        if (css[i] is '"' or '\'') return EndOfString(css, i);
        if (!IsNameStart(css, i)) return i + 1;
        var end = EndOfName(css, i);
        var isUrl = end - i == 3 && string.Compare(css, i, "url", 0, 3, StringComparison.OrdinalIgnoreCase) == 0;
        return isUrl && StartsWith(css, end, "(") ? EndOfUrl(css, end + 1) : end;
    }

    public static bool StartsWith(string css, int i, string text) => string.CompareOrdinal(css, i, text, 0, text.Length) == 0;

    /// <summary>Skips comments too.</summary>
    public static int SkipSpace(string css, int i)
    {
        while (i < css.Length)
        {
            if (char.IsWhiteSpace(css[i])) i++;
            else if (StartsWith(css, i, "/*")) i = EndOfComment(css, i);
            else break;
        }
        return i;
    }

    public static int ClosingParenthesis(string css, int open)
    {
        var depth = 0;
        var i = open;
        for (; i < css.Length; i = End(css, i))
        {
            if (css[i] == '(') depth++;
            else if (css[i] == ')' && --depth == 0) break;
        }
        return i;
    }

    public static bool IsNameStart(string css, int i)
    {
        if (i >= css.Length) return false;
        if (css[i] == '-') i++;
        return i < css.Length && (css[i] == '-' || IsNameCharacter(css[i]) && css[i] is not (>= '0' and <= '9') || IsEscape(css, i));
    }

    public static int EndOfName(string css, int i)
    {
        while (i < css.Length)
        {
            if (IsEscape(css, i)) i = ReadEscape(css, i, out _);
            else if (IsNameCharacter(css[i])) i++;
            else break;
        }
        return i;
    }

    /// <summary>The name that a written name stands for: "md\:flex" is "md:flex".</summary>
    public static string Unescape(string name)
    {
        var result = new StringBuilder();
        for (var i = 0; i < name.Length;)
        {
            if (!IsEscape(name, i)) { result.Append(name[i++]); continue; }
            i = ReadEscape(name, i, out var text);
            result.Append(text);
        }
        return result.ToString();
    }

    private static bool IsNameCharacter(char c) => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '-' or '_' or >= '\x80';

    private static bool IsEscape(string css, int i) => css[i] == '\\' && i + 1 < css.Length && css[i + 1] is not ('\n' or '\r' or '\f');

    /// <summary>Returns where it ends: after one character, or after up to six hex digits and a space.</summary>
    private static int ReadEscape(string css, int i, out string text)
    {
        var start = i + 1;
        var end = start;
        while (end < css.Length && end - start < 6 && Uri.IsHexDigit(css[end])) end++;
        if (end == start)
        {
            text = css.Substring(start, 1);
            return start + 1;
        }
        var code = int.Parse(css.Substring(start, end - start), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        text = code is 0 or > 0x10FFFF or >= 0xD800 and <= 0xDFFF ? "\uFFFD" : char.ConvertFromUtf32(code);
        return end < css.Length && char.IsWhiteSpace(css[end]) ? end + 1 : end;
    }

    private static int EndOfComment(string css, int i) =>
        css.IndexOf("*/", i + 2, StringComparison.Ordinal) is >= 0 and var end ? end + 2 : css.Length;

    /// <summary>As in browsers, a string without a closing quote ends with its line.</summary>
    private static int EndOfString(string css, int i)
    {
        var quote = css[i++];
        while (i < css.Length && css[i] != quote && css[i] != '\n') i += css[i] == '\\' ? 2 : 1;
        return Math.Min(i + 1, css.Length);
    }

    /// <summary>Of a URL without quotes. With quotes, it's an ordinary function with a string, whose "(" comes next.</summary>
    private static int EndOfUrl(string css, int i)
    {
        var start = SkipSpaceOnly(css, i);
        if (start < css.Length && css[start] is '"' or '\'') return i - 1;
        while (start < css.Length && css[start] != ')') start += css[start] == '\\' ? 2 : 1;
        return Math.Min(start + 1, css.Length);
    }

    /// <summary>In a URL, "/*" doesn't start a comment.</summary>
    private static int SkipSpaceOnly(string css, int i)
    {
        while (i < css.Length && char.IsWhiteSpace(css[i])) i++;
        return i;
    }
}
