namespace Fibra;

/// <summary>A component as a value (spec 2.4), from the generated "X.Component". Equal when it names the same component.</summary>
public sealed class Component<TProps>(Type type, Func<TProps, object?, Element> create) : IEquatable<Component<TProps>>
{
    private readonly Type _type = type;

    public Element CreateFrom(TProps props, object? key = null) => create(props, key);

    public bool Equals(Component<TProps>? other) => other is not null && _type == other._type;
    public override bool Equals(object? obj) => Equals(obj as Component<TProps>);
    public override int GetHashCode() => _type.GetHashCode();

    public static bool operator ==(Component<TProps>? left, Component<TProps>? right) => Equals(left, right);
    public static bool operator !=(Component<TProps>? left, Component<TProps>? right) => !Equals(left, right);
}

/// <summary>For generated code.</summary>
public static class ComponentFactory<TComponent, TProps> where TComponent : IComponent<TProps>
{
    public static Element Create(TProps props, object? key) => new ComponentElement<TComponent, TProps>(props, key);
}
