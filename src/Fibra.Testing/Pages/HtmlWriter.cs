using System.Text;

namespace Fibra.Testing.Pages;

/// <summary>Writes the page as HTML. Controls have the value that they show now.</summary>
internal static class HtmlWriter
{
    private static readonly HashSet<string> Void = ["area", "base", "br", "col", "embed", "hr", "img", "input", "link", "meta", "source", "track", "wbr"];

    public static string Outer(PageNode node) => node.Tag == "" ? Escape(node.Text) : OpenTag(node) + (IsVoid(node) ? "" : $"{Inner(node)}</{node.Tag}>");
    public static string Inner(PageNode node) => node.InnerHtml ?? (node.Tag == "textarea" ? Escape(node.Value) : string.Concat(node.Children.Select(Outer)));

    public static string OpenTag(PageNode node)
    {
        var attributes = new OrderedDictionary<string, string>(node.Attributes);
        if (node.IsTextBox && node.Tag == "input" && node.Value != "") attributes["value"] = node.Value;
        if (node.IsCheckable && node.IsChecked) attributes["checked"] = "";
        if (node.Tag == "option" && node.Closest("select")?.SelectedOptions.Contains(node) == true) attributes["selected"] = "";
        if (node.Style.Count > 0) attributes["style"] = string.Join("; ", node.Style.Select(s => $"{s.Key}: {s.Value}"));
        return $"<{node.Tag}{string.Concat(attributes.Select(a => a.Value == "" ? " " + a.Key : $" {a.Key}=\"{Escape(a.Value).Replace("\"", "&quot;")}\""))}>";
    }

    /// <summary>With one element per line, for people. An element that only has text stays on one line.</summary>
    public static string Pretty(IEnumerable<PageNode> nodes)
    {
        var html = new StringBuilder();
        foreach (var node in nodes) Write(html, node, 0);
        return html.ToString().TrimEnd();
    }

    private static void Write(StringBuilder html, PageNode node, int depth)
    {
        var indent = new string(' ', depth * 2);
        if (node.Tag == "")
        {
            if (!string.IsNullOrWhiteSpace(node.Text)) html.Append(indent).AppendLine(Escape(node.Text.Trim()));
            return;
        }
        if (node.Children.All(child => child.Tag == ""))
        {
            html.Append(indent).AppendLine(Outer(node));
            return;
        }
        html.Append(indent).AppendLine(OpenTag(node));
        foreach (var child in node.Children) Write(html, child, depth + 1);
        html.Append(indent).AppendLine($"</{node.Tag}>");
    }

    private static bool IsVoid(PageNode node) => Void.Contains(node.Tag);
    private static string Escape(string text) => text.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");
}
