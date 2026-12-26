using Fibra.Testing.Pages;

namespace Fibra.Testing.Queries;

/// <summary>What a screen reader calls an element. Follows the main steps of the W3C's "Accessible Name and Description Computation".</summary>
internal static class AccessibleName
{
    /// <summary>These are called by what's in them.</summary>
    private static readonly HashSet<string> NamedByContent = ["button", "cell", "checkbox", "columnheader", "gridcell", "heading", "link", "menuitem",
        "menuitemcheckbox", "menuitemradio", "option", "radio", "row", "rowheader", "switch", "tab", "tooltip", "treeitem"];

    private static readonly HashSet<string> Inline = ["a", "abbr", "b", "bdi", "bdo", "cite", "code", "em", "i", "kbd", "mark", "q", "s", "small", "span", "strong", "sub", "sup", "u", "var"];

    public static string Of(PageNode node)
    {
        if (LabelsOf(node).Select(TextOf.Normalize).Where(text => text != "").ToList() is { Count: > 0 } labels) return string.Join(' ', labels);
        var name = node.Tag switch
        {
            "img" or "area" => node.Attribute("alt"),
            "input" => OfButton(node),
            "svg" => ContentOf(node, "title"),
            "fieldset" => ContentOf(node, "legend"),
            "table" => ContentOf(node, "caption"),
            "figure" => ContentOf(node, "figcaption"),
            "optgroup" or "option" => node.Attribute("label"),
            _ => null,
        };
        // Not for a section: its role depends on its name.
        if (string.IsNullOrEmpty(name) && node.Tag != "section" && NamedByContent.Contains(Roles.Of(node) ?? "")) name = Content(node);
        if (string.IsNullOrWhiteSpace(name)) name = node.Attribute("title") ?? node.Attribute("placeholder") ?? "";
        return TextOf.Normalize(name);
    }

    /// <summary>What names it explicitly: ARIA attributes, or else its label elements.</summary>
    public static IEnumerable<string> LabelsOf(PageNode node)
    {
        if (node.Attribute("aria-labelledby") is { } ids)
            return ids.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(id => node.Top.Elements.FirstOrDefault(e => e.Attribute("id") == id)).OfType<PageNode>().Select(Content);
        if (!string.IsNullOrWhiteSpace(node.Attribute("aria-label"))) return [node.Attribute("aria-label")!];
        if (!node.IsField && node.Tag is not ("meter" or "output" or "progress")) return [];
        return node.Top.Elements.Where(e => e.Tag == "label" && UserActions.ControlOf(e) == node).Select(Content);
    }

    private static string? OfButton(PageNode input) => input.Type switch
    {
        "submit" => input.Attribute("value") ?? input.DefaultValue ?? "Submit",
        "reset" => input.Attribute("value") ?? input.DefaultValue ?? "Reset",
        "button" => input.Value,
        "image" => input.Attribute("alt") ?? "Submit",
        _ => null,
    };

    private static string? ContentOf(PageNode node, string tag) => node.Children.FirstOrDefault(child => child.Tag == tag) is { } child ? Content(child) : null;

    private static string Content(PageNode node) => node.InnerHtml is null ? string.Concat(node.Children.Select(Part)) : node.TextContent;

    private static string Part(PageNode node)
    {
        if (node.Tag == "") return node.TextContent;
        if (node.IsField && node.Tag != "button") return "";
        if (Visibility.IsInaccessible(node)) return "";
        var text = node.Attribute("aria-label") ?? (node.Tag == "img" ? node.Attribute("alt") : null) ?? Content(node);
        return Inline.Contains(node.Tag) ? text : $" {text} ";
    }
}
