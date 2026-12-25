namespace Fibra.Compiler;

/// <summary>Which attributes the HTML and SVG elements have. Read from Fibra.Html, so that there's one list of them.</summary>
/// <param name="elements">The name of each element's props type, such as "ButtonProps", by tag name.</param>
/// <param name="attributes">The attributes of each props type.</param>
public sealed class HtmlCatalog(IReadOnlyDictionary<string, string> elements, IReadOnlyDictionary<string, HashSet<string>> attributes) : IEquatable<HtmlCatalog>
{
    /// <summary>What HTML calls them, where React's DOM names differ by more than case.</summary>
    private static readonly Dictionary<string, string> HtmlNames = new() { ["class"] = "className", ["for"] = "htmlFor" };

    /// <summary>Null for an element that doesn't exist.</summary>
    public string? PropsTypeOf(string element) => elements.TryGetValue(element, out var type) ? type : null;

    /// <summary>False also when the props type is unknown, because then nothing can be said about it.</summary>
    public bool Lacks(string? propsType, string attribute) =>
        propsType is not null && attributes.TryGetValue(propsType, out var names) && !names.Contains(attribute);

    /// <summary>The attribute that was probably meant, or null.</summary>
    public string? Suggest(string? propsType, string attribute)
    {
        if (propsType is null || !attributes.TryGetValue(propsType, out var names)) return null;
        var written = names.Select(name => (Name: name, As: name)).Concat(HtmlNames.Where(h => names.Contains(h.Value)).Select(h => (Name: h.Value, As: h.Key)));
        var closest = written.Select(w => (w.Name, Distance: Distance(w.As.ToLowerInvariant(), attribute.ToLowerInvariant())))
            .OrderBy(n => n.Distance).ThenBy(n => n.Name, StringComparer.Ordinal).FirstOrDefault();
        return closest.Name is not null && closest.Distance <= Math.Min(2, attribute.Length / 3) ? closest.Name : null;
    }

    /// <summary>How many letters have to be added, removed or replaced.</summary>
    private static int Distance(string from, string to)
    {
        var row = Enumerable.Range(0, to.Length + 1).ToArray();
        for (var i = 1; i <= from.Length; i++)
        {
            var diagonal = row[0];
            row[0] = i;
            for (var j = 1; j <= to.Length; j++)
            {
                var replaced = diagonal + (from[i - 1] == to[j - 1] ? 0 : 1);
                diagonal = row[j];
                row[j] = Math.Min(replaced, Math.Min(row[j], row[j - 1]) + 1);
            }
        }
        return row[to.Length];
    }

    private IReadOnlyDictionary<string, string> Elements => elements;
    private IReadOnlyDictionary<string, HashSet<string>> Attributes => attributes;

    public bool Equals(HtmlCatalog? other) => ReferenceEquals(this, other) || (other is not null
        && elements.Count == other.Elements.Count && elements.All(e => other.PropsTypeOf(e.Key) == e.Value)
        && attributes.Count == other.Attributes.Count && attributes.All(a => other.Attributes.TryGetValue(a.Key, out var names) && names.SetEquals(a.Value)));
    public override bool Equals(object? obj) => Equals(obj as HtmlCatalog);
    public override int GetHashCode() => elements.Count;
}
