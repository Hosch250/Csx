using System.Globalization;

namespace Fibra;

/// <summary>An attribute that takes text or a number, such as width.</summary>
public readonly union StringOrNumber(string?, int, long, double, decimal);

/// <summary>An attribute that takes true, false or a word, such as download.</summary>
public readonly union BoolOrString(bool, string?);

/// <summary>A select's value: a list when it has "multiple".</summary>
public readonly union SelectValue(string?, int, long, IEnumerable<string>);

/// <summary>The argument of dangerouslySetInnerHTML.</summary>
public sealed class InnerHtml
{
    public string? __html { get; init; }
}

internal static class AttributeText
{
    /// <summary>In the invariant culture, because it's for the browser and not for people.</summary>
    public static string? Of(object? value) => value switch
    {
        null => null,
        bool flag => flag ? "true" : "false",
        IFormattable number => number.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString(),
    };
}

/// <summary>The style attribute: style={new() { color = "red", marginTop = 8 }}. A plain number is in px, as in React.</summary>
public sealed partial class Style
{
    private readonly Dictionary<string, string> _values = [];

    internal IReadOnlyDictionary<string, string> Values => _values;

    /// <summary>Any property by its CSS name, for custom ones such as "--gap". Numbers get no unit.</summary>
    public StringOrNumber? this[string name] { init => Set(name, value, unit: ""); }

    private void Set(string name, StringOrNumber? value, string unit = "px")
    {
        if (AttributeText.Of(value?.Value) is not { } text) return;
        _values[name] = value?.Value is string || text == "0" ? text : text + unit;
    }
}
