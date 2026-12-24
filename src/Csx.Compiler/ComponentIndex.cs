namespace Csx.Compiler;

public enum RestKind { None, Intrinsic, Component }

/// <summary>What the lowering needs to know about a component to split off its [Rest] attributes.</summary>
/// <param name="Props">The declared props, without the [Rest] parameter.</param>
/// <param name="RestType">The rest type's last name, such as "ButtonProps".</param>
public sealed record ComponentSignature(
    string Name, IReadOnlyList<string> Props, string RestName, RestKind Rest, string RestType, bool IsLazy = false)
{
    public bool Equals(ComponentSignature? other) =>
        other is not null && (Name, RestName, Rest, RestType, IsLazy) == (other.Name, other.RestName, other.Rest, other.RestType, other.IsLazy) && Props.SequenceEqual(other.Props);

    public override int GetHashCode() => Name.GetHashCode();
}

/// <summary>
/// The components with a [Rest] parameter that a file can use, by simple name. The lowering runs before C# binds names,
/// so when two such components share a name, the first one counts: list the project's own first.
/// </summary>
public sealed class ComponentIndex : IEquatable<ComponentIndex>
{
    public static readonly ComponentIndex Empty = new([]);

    private readonly ComponentSignature[] _signatures;

    public ComponentIndex(IEnumerable<ComponentSignature> signatures) =>
        _signatures = signatures.Where(s => s.Rest != RestKind.None).ToArray();

    public ComponentIndex Concat(ComponentIndex other) => new(_signatures.Concat(other._signatures));

    /// <param name="tagName">May be qualified, as in "Ui.Button".</param>
    public ComponentSignature? Find(string tagName)
    {
        var name = tagName.Substring(tagName.LastIndexOf('.') + 1);
        return _signatures.FirstOrDefault(s => s.Name == name);
    }

    public bool Equals(ComponentIndex? other) => other is not null && _signatures.SequenceEqual(other._signatures);
    public override bool Equals(object? obj) => Equals(obj as ComponentIndex);
    public override int GetHashCode() => _signatures.Length;
}
