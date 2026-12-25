namespace Fibra.Browser;

/// <summary>An element's data-* attributes, by their names in JavaScript: "userId" is data-user-id.</summary>
public sealed class Dataset
{
    private readonly DomElement _element;

    internal Dataset(DomElement element) => _element = element;

    /// <summary>Null when the element doesn't have the attribute. Setting it to null removes it.</summary>
    public string? this[string name]
    {
        get => _element.GetAttribute(AttributeOf(name));
        set
        {
            if (value is null) _element.RemoveAttribute(AttributeOf(name));
            else _element.SetAttribute(AttributeOf(name), value);
        }
    }

    private static string AttributeOf(string name) =>
        "data-" + string.Concat(name.Select(c => char.IsAsciiLetterUpper(c) ? "-" + char.ToLowerInvariant(c) : c.ToString()));
}

public partial class DomElement
{
    public Dataset Dataset => new(this);
}
