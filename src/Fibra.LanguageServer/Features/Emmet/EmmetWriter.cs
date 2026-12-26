using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Fibra.LanguageServer.Features.Emmet;

/// <summary>Writes an abbreviation as CSX, with stops for the caret where something is left to fill in.</summary>
/// <param name="isTag">Whether there's an element or component with a name.</param>
/// <param name="styleOf">The constant for a CSS class, such as "CardStyles.IsOpen", or null if the component's CSS file doesn't have it.</param>
internal sealed partial class EmmetWriter(Func<string, bool> isTag, Func<string, string?> styleOf)
{
    /// <summary>Marks a stop. From Unicode's private use area.</summary>
    private const char Stop = '\uE000';
    private const int MaxElements = 1000;

    private static readonly HashSet<string> Void = ["area", "base", "br", "col", "embed", "hr", "img", "input", "link", "meta", "param", "source", "track", "wbr"];
    private static readonly HashSet<string> Inline =
        ["a", "abbr", "b", "br", "button", "cite", "code", "em", "i", "img", "input", "kbd", "label", "mark", "q", "s", "samp", "select", "small", "span", "strong", "sub", "sup", "textarea", "time", "u", "var"];
    private static readonly HashSet<string> Flags =
        ["autoFocus", "autoPlay", "checked", "controls", "defaultChecked", "disabled", "hidden", "loop", "multiple", "muted", "open", "readOnly", "required", "selected"];

    /// <summary>The attributes that an element is of little use without.</summary>
    private static readonly Dictionary<string, string[]> Usual = new()
    {
        ["a"] = ["href"], ["img"] = ["src", "alt"], ["input"] = ["type"], ["label"] = ["htmlFor"], ["iframe"] = ["src"], ["option"] = ["value"],
    };

    private int _elements;

    /// <summary>The snippet and how it looks without stops, or null if a tag doesn't exist or there are too many.</summary>
    /// <param name="parent">The name of the element around it, if any.</param>
    /// <param name="isExpression">Whether it has to be one element, because it's in C#.</param>
    public (string Snippet, string Preview)? Write(EmmetNode root, string? parent, bool isExpression)
    {
        _elements = 0;
        if (WriteAll(root.Children, parent, number: 1, count: 1) is not { } elements) return null;
        var text = isExpression && elements.Count > 1 ? $"<>{Block(elements)}</>" : string.Join("\n", elements);
        return (ToSnippet(text), text.Replace(Stop.ToString(), "").Replace("\t", "  "));
    }

    private List<string>? WriteAll(IEnumerable<EmmetNode> nodes, string? parent, int number, int count)
    {
        var written = new List<string>();
        foreach (var node in nodes)
        {
            for (var i = 1; i <= (node.Repeat ?? 1); i++)
            {
                var (own, of) = node.Repeat is { } repeat ? (i, repeat) : (number, count);
                if (++_elements > MaxElements) return null;
                if (node.IsGroup)
                {
                    if (WriteAll(node.Children, parent, own, of) is not { } inner) return null;
                    written.AddRange(inner);
                }
                else if (WriteElement(node, parent, own, of) is { } element) written.Add(element);
                else return null;
            }
        }
        return written;
    }

    private string? WriteElement(EmmetNode node, string? parent, int number, int count)
    {
        string Fill(string text) => FillNumbers(text, number, count);
        var name = node.Name is null ? ImpliedName(parent) : Fill(node.Name);
        if (!isTag(name) || WriteAll(node.Children, name, number, count) is not { } children) return null;

        var open = $"<{name}{ClassAttribute([.. node.Classes.Select(Fill)])}{string.Concat(AttributesOf(node, name).Select(a => Write(a, Fill)))}";
        var text = node.Text is null ? "" : Fill(node.Text);
        if (children.Count == 0 && text == "")
            return Void.Contains(name) || char.IsUpper(name[0]) ? open + "/>" : $"{open}>{Stop}</{name}>";
        var staysOnLine = children.Count == 0 || (node.Children is [{ IsGroup: false } only] && Inline.Contains(only.Name ?? ImpliedName(name)) && !children[0].Contains('\n'));
        return $"{open}>{(staysOnLine ? text + string.Concat(children) : Block(text == "" ? children : [text, .. children]))}</{name}>";
    }

    /// <summary>One step deeper, on lines of their own.</summary>
    private static string Block(IEnumerable<string> lines) => $"\n\t{string.Join("\n", lines).Replace("\n", "\n\t")}\n";

    private static IEnumerable<EmmetAttribute> AttributesOf(EmmetNode node, string name)
    {
        var usual = Usual.GetValueOrDefault(name, []);
        var written = node.Attributes.Select(a => a with { Name = a.Name switch { "class" => "className", "for" => "htmlFor", var other => other } }).ToList();
        return usual.Where(u => written.All(w => w.Name != u)).Select(u => new EmmetAttribute(u, null)).Concat(written);
    }

    private static string Write(EmmetAttribute attribute, Func<string, string> fill) => attribute.Value switch
    {
        null => Flags.Contains(attribute.Name) ? $" {attribute.Name}" : $" {attribute.Name}=\"{Stop}\"",
        ['{', ..] expression => $" {attribute.Name}={expression}",
        var value when value.Contains('"') => $" {attribute.Name}='{fill(value)}'",
        var value => $" {attribute.Name}=\"{fill(value)}\"",
    };

    private string ClassAttribute(List<string> classes)
    {
        if (classes.Count == 0) return "";
        var styles = classes.Select(styleOf).ToList();
        if (styles.All(style => style is null)) return $" className=\"{string.Join(" ", classes)}\"";
        return styles is [var single] ? $" className={{{single}}}"
            : $" className={{$\"{string.Join(" ", classes.Zip(styles, (name, style) => style is null ? name : $"{{{style}}}"))}\"}}";
    }

    private static string ImpliedName(string? parent) => parent switch
    {
        "ul" or "ol" or "menu" => "li",
        "table" or "tbody" or "thead" or "tfoot" => "tr",
        "tr" => "td",
        "select" or "optgroup" or "datalist" => "option",
        not null when Inline.Contains(parent) => "span",
        _ => "div",
    };

    /// <summary>"$" is the number, "$$" has two digits, "$@5" starts at five, and "$@-" counts down.</summary>
    private static string FillNumbers(string text, int number, int count) => Numbers().Replace(text, match =>
    {
        var start = match.Groups["start"] is { Success: true, Value: var written } ? int.Parse(written, CultureInfo.InvariantCulture) : 1;
        var value = start + (match.Groups["down"].Success ? count - number : number - 1);
        return value.ToString(CultureInfo.InvariantCulture).PadLeft(match.Groups["digits"].Length, '0');
    });

    [GeneratedRegex(@"(?<digits>\$+)(@(?<down>-)?(?<start>\d{1,6})?)?")]
    private static partial Regex Numbers();

    /// <summary>The caret ends up at the last stop, or after the text if there's none.</summary>
    private static string ToSnippet(string text)
    {
        var last = text.LastIndexOf(Stop);
        var snippet = new StringBuilder();
        var stops = 0;
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == Stop) snippet.Append('$').Append(i == last ? 0 : ++stops);
            else if (text[i] is '$' or '}' or '\\') snippet.Append('\\').Append(text[i]);
            else snippet.Append(text[i]);
        }
        return snippet.ToString();
    }
}
