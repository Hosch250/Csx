using System.Collections;
using System.Runtime.CompilerServices;

namespace Fibra;

/// <summary>Collects the attributes that aren't declared props (spec 2.3).</summary>
[AttributeUsage(AttributeTargets.Parameter)]
public sealed class RestAttribute : Attribute;

/// <summary>Makes a nullable prop one that callers must pass, even if only null.</summary>
[AttributeUsage(AttributeTargets.Parameter)]
public sealed class RequiredPropAttribute : Attribute;

/// <summary>A prop the caller may leave out. The component then applies its own default.</summary>
public readonly struct Optional<T>(T value)
{
    public bool HasValue { get; } = true;
    public T Value { get; } = value;

    public static implicit operator Optional<T>(T value) => new(value);
}

/// <summary>The content between a component's tags. Equal when it has the same elements and equal text.</summary>
[CollectionBuilder(typeof(Children), nameof(Create))]
public readonly struct Children : IEnumerable<Node?>, IEquatable<Children>
{
    private readonly Node?[]? _nodes;

    private Children(Node?[] nodes) => _nodes = nodes;

    public static Children Create(ReadOnlySpan<Node?> nodes) => new(nodes.ToArray());

    public IEnumerator<Node?> GetEnumerator() => ((IEnumerable<Node?>)(_nodes ?? [])).GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    public bool Equals(Children other) =>
        this.Select(node => node?.Value).SequenceEqual(other.Select(node => node?.Value));
    public override bool Equals(object? obj) => obj is Children other && Equals(other);
    public override int GetHashCode() => _nodes?.Length ?? 0;
    public static bool operator ==(Children left, Children right) => left.Equals(right);
    public static bool operator !=(Children left, Children right) => !left.Equals(right);
}

/// <summary>Groups children without an element of its own. "&lt;&gt;…&lt;/&gt;" lowers to it.</summary>
public sealed class Fragment : IComponent<Fragment.Props>
{
    public sealed record Props : PropsBase
    {
        public Children children { get; init; }
    }

    public static Element Create(Children children = default, object? key = null) =>
        new ComponentElement<Fragment, Props>(new() { children = children }, key);

    public static Node? Render(Props props) => props.children;
}
