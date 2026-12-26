using Fibra.Testing.Pages;

namespace Fibra.Testing.Queries;

/// <summary>Whether a person can find an element. Only the page itself counts: a test doesn't load CSS files.</summary>
internal static class Visibility
{
    public static bool IsHidden(PageNode node) => node.Path.Any(HidesContent)
        || node.Path.Select(n => n.Style.GetValueOrDefault("visibility")).FirstOrDefault(v => v is not null) is "hidden" or "collapse"
        || node.Path.Zip(node.Path.Skip(1)).Any(pair => pair is { First.Tag: not "summary", Second.Tag: "details" } && !pair.Second.Attributes.ContainsKey("open"));

    /// <summary>Whether screen readers skip it.</summary>
    public static bool IsInaccessible(PageNode node) => IsHidden(node) || node.Path.Any(n => n.Attribute("aria-hidden") == "true");

    private static bool HidesContent(PageNode node) => node.IsHeldBack
        || node.Attributes.ContainsKey("hidden")
        || node.Style.GetValueOrDefault("display")?.StartsWith("none", StringComparison.Ordinal) == true
        || node.Tag is "script" or "style" or "template"
        || node is { Tag: "input", Type: "hidden" }
        || (node.Tag == "dialog" && !node.Attributes.ContainsKey("open"));
}
