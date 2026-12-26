using Fibra.Testing.Pages;

namespace Fibra.Testing.Queries;

internal static class TextOf
{
    /// <summary>As a page shows it: without space at the ends, and with one space in place of several.</summary>
    public static string Normalize(string text) => string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>The text directly in an element, without that of the elements in it.</summary>
    public static string Own(PageNode node) => Normalize(string.Concat(node.Children.Where(c => c.Tag == "").Select(c => c.TextContent)));
}
