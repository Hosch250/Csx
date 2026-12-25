namespace Fibra.Compiler;

/// <param name="IsFirst">Whether the component comes before every other component with its name.</param>
public sealed record NameClash(DeclaredType Component, DeclaredType Other, bool IsFirst);

/// <summary>Components that share their name with another type in the same namespace (spec 2.3).</summary>
public sealed class NameClashes : IEquatable<NameClashes>
{
    public static readonly NameClashes None = new([]);

    private readonly IReadOnlyList<NameClash> _clashes;

    private NameClashes(IReadOnlyList<NameClash> clashes) => _clashes = clashes;

    public bool IsEmpty => _clashes.Count == 0;

    public static NameClashes Find(IEnumerable<DeclaredType> types)
    {
        var clashes = new List<NameClash>();
        foreach (var group in types.GroupBy(t => (t.Namespace, t.Name)).Select(g => g.ToList()).Where(g => g.Count > 1))
            for (var i = 0; i < group.Count; i++)
            {
                if (group[i].Kind != DeclaredType.Component) continue;
                if (group.Where((other, j) => j != i && IsClash(group[i], other)).FirstOrDefault() is { } other)
                    clashes.Add(new(group[i], other, group.FindIndex(t => t.Kind == DeclaredType.Component) == i));
            }
        return clashes.Count == 0 ? None : new(clashes);
    }

    /// <summary>
    /// A component is a partial class, so a class can add members to it. A generic one also has a class without type
    /// parameters.
    /// </summary>
    private static bool IsClash(DeclaredType component, DeclaredType other) => other.Kind switch
    {
        DeclaredType.Component => true,
        DeclaredType.PartialClass => false,
        _ => other.Arity == component.Arity || other.Arity == 0,
    };

    /// <summary>Whether a component in the file has a clash.</summary>
    public bool Concern(string path) => _clashes.Any(c => c.Component.Path == path);

    public NameClash? Of(string space, string component, string path) =>
        _clashes.FirstOrDefault(c => (c.Component.Namespace, c.Component.Name, c.Component.Path) == (space, component, path));

    public bool Equals(NameClashes? other) => other is not null && _clashes.SequenceEqual(other._clashes);
    public override bool Equals(object? obj) => Equals(obj as NameClashes);
    public override int GetHashCode() => _clashes.Count;
}
