using System.Collections.Immutable;

namespace Fibra;

/// <summary>The part of an address after "?", without escapes. A name can be there more than once.</summary>
public sealed class QueryValues
{
    private readonly ImmutableArray<(string Name, string Value)> _values;

    private QueryValues(ImmutableArray<(string Name, string Value)> values) => _values = values;

    /// <summary>The first value with this name, or null. "?done" has the value "".</summary>
    public string? this[string name] => GetAll(name).FirstOrDefault();

    public IEnumerable<string> GetAll(string name) => _values.Where(v => v.Name == name).Select(v => v.Value);

    /// <summary>Empty, or with a "?" in front.</summary>
    public override string ToString() => _values.IsEmpty ? "" : "?" + string.Join('&', _values.Select(v => v.Value == "" ? Escape(v.Name) : $"{Escape(v.Name)}={Escape(v.Value)}"));

    /// <param name="query">Without the "?".</param>
    internal static QueryValues Parse(string query) => new([.. query.Split('&', StringSplitOptions.RemoveEmptyEntries).Select(part =>
        part.IndexOf('=') is >= 0 and var at ? (Unescape(part[..at]), Unescape(part[(at + 1)..])) : (Unescape(part), ""))]);

    /// <summary>The value takes the place of the old one, so that the address changes as little as possible.</summary>
    internal QueryValues With(string name, string? value)
    {
        var at = _values.Select(v => v.Name).ToList().IndexOf(name);
        var others = _values.RemoveAll(v => v.Name == name);
        return new(value is null ? others : others.Insert(at < 0 ? others.Length : at, (name, value)));
    }

    internal bool Contains(QueryValues other) => other._values.All(_values.Contains);

    private static string Escape(string text) => Uri.EscapeDataString(text);
    // Forms write a space as "+".
    private static string Unescape(string text) => Uri.UnescapeDataString(text.Replace('+', ' '));
}
