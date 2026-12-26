using Fibra.Testing.Pages;

namespace Fibra.Testing.Queries;

/// <summary>What an element is to a screen reader: its role attribute, or what HTML defines for its tag.</summary>
internal static class Roles
{
    private static readonly Dictionary<string, string> ByTag = new()
    {
        ["article"] = "article", ["aside"] = "complementary", ["blockquote"] = "blockquote", ["button"] = "button", ["caption"] = "caption",
        ["code"] = "code", ["datalist"] = "listbox", ["del"] = "deletion", ["details"] = "group", ["dialog"] = "dialog", ["em"] = "emphasis",
        ["fieldset"] = "group", ["figure"] = "figure", ["form"] = "form", ["h1"] = "heading", ["h2"] = "heading", ["h3"] = "heading",
        ["h4"] = "heading", ["h5"] = "heading", ["h6"] = "heading", ["hr"] = "separator", ["ins"] = "insertion", ["li"] = "listitem",
        ["main"] = "main", ["math"] = "math", ["menu"] = "list", ["meter"] = "meter", ["nav"] = "navigation", ["ol"] = "list",
        ["optgroup"] = "group", ["option"] = "option", ["output"] = "status", ["p"] = "paragraph", ["progress"] = "progressbar",
        ["search"] = "search", ["strong"] = "strong", ["table"] = "table", ["tbody"] = "rowgroup", ["td"] = "cell", ["textarea"] = "textbox",
        ["tfoot"] = "rowgroup", ["thead"] = "rowgroup", ["time"] = "time", ["tr"] = "row", ["ul"] = "list",
    };

    public static string? Of(PageNode node) => node.Attribute("role")?.Split(' ', StringSplitOptions.RemoveEmptyEntries) is [var role, ..] ? role : node.Tag switch
    {
        "a" or "area" => node.Attributes.ContainsKey("href") ? "link" : null,
        "input" => OfInput(node),
        "img" => node.Attribute("alt") == "" ? "presentation" : "img",
        "select" => node.Attributes.ContainsKey("multiple") || (int.TryParse(node.Attribute("size"), out var size) && size > 1) ? "listbox" : "combobox",
        "th" => node.Attribute("scope") == "row" ? "rowheader" : "columnheader",
        // Only those of the page itself, not of a part of it.
        "header" => IsInSection(node) ? null : "banner",
        "footer" => IsInSection(node) ? null : "contentinfo",
        "section" => AccessibleName.Of(node) == "" ? null : "region",
        var tag => ByTag.GetValueOrDefault(tag),
    };

    private static string? OfInput(PageNode node) => node.Type switch
    {
        "button" or "submit" or "reset" or "image" => "button",
        "checkbox" => "checkbox",
        "radio" => "radio",
        "number" => "spinbutton",
        "range" => "slider",
        "text" or "email" or "tel" or "url" => node.Attributes.ContainsKey("list") ? "combobox" : "textbox",
        "search" => node.Attributes.ContainsKey("list") ? "combobox" : "searchbox",
        _ => null,
    };

    private static bool IsInSection(PageNode node) => node.Closest("article", "aside", "main", "nav", "section") is not null;
}
