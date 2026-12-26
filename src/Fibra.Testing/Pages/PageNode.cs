namespace Fibra.Testing.Pages;

/// <summary>An element or, without a tag, a text node. Its other parts are what form controls hold, and what JavaScript sees.</summary>
internal sealed partial class PageNode(string tag) : PageObject($"<{tag}>")
{
    public string Tag { get; } = tag;
    public bool IsSvg { get; init; }
    public string Text { get; set; } = "";
    /// <summary>From dangerouslySetInnerHTML. It isn't parsed, so queries don't look into it.</summary>
    public string? InnerHtml { get; set; }
    /// <summary>Whether a Suspense shows its fallback instead.</summary>
    public bool IsHeldBack { get; set; }

    /// <summary>Whether a dialog was opened with showModal(), so that Escape closes it.</summary>
    public bool IsModal { get; set; }

    public PageNode? Parent { get; private set; }
    public List<PageNode> Children { get; } = [];
    public OrderedDictionary<string, string> Attributes { get; } = [];
    public OrderedDictionary<string, string> Style { get; } = [];

    public IEnumerable<PageNode> Descendants => Children.SelectMany(child => child.Descendants.Prepend(child));
    public IEnumerable<PageNode> Elements => Descendants.Where(node => node.Tag != "");

    /// <summary>The node itself, and what it's in.</summary>
    public IEnumerable<PageNode> Path
    {
        get
        {
            for (var node = this; node is not null; node = node.Parent) yield return node;
        }
    }

    public PageNode Top => Path.Last();
    public PageNode? Closest(params string[] tags) => Path.FirstOrDefault(node => tags.Contains(node.Tag));
    public string? Attribute(string name) => Attributes.GetValueOrDefault(name);

    public string TextContent => Tag == "" ? (IsHeldBack ? "" : Text) : InnerHtml is { } html ? TextIn(html) : string.Concat(Children.Select(child => child.TextContent));

    private static string TextIn(string html) =>
        System.Net.WebUtility.HtmlDecode(Tags.Replace(html, ""));

    [System.Text.RegularExpressions.GeneratedRegex("<[^>]*>")]
    private static partial System.Text.RegularExpressions.Regex Tags { get; }

    public void Insert(PageNode child, PageNode? before)
    {
        child.Remove();
        var index = before is null ? Children.Count : Children.IndexOf(before);
        if (index < 0) throw new InvalidOperationException("The node to insert before isn't a child of the parent.");
        Children.Insert(index, child);
        child.Parent = this;
    }

    public void Remove()
    {
        Parent?.Children.Remove(this);
        Parent = null;
    }

    /// <summary>An empty value removes the property.</summary>
    public void SetStyle(string name, string value)
    {
        if (value == "") Style.Remove(name);
        else Style[name] = value;
    }
}
