namespace Fibra;

/// <summary>An immutable description of what to render. Creating one doesn't run any component.</summary>
public abstract class Element(object? key)
{
    public object? Key { get; } = key;
}

/// <summary>An HTML element. <paramref name="props"/> is the catalog's props object, or null.</summary>
public sealed class IntrinsicElement(string tag, object? key, object? props, IReadOnlyList<Node?> children) : Element(key)
{
    public string Tag { get; } = tag;
    public object? Props { get; } = props;
    public IReadOnlyList<Node?> Children { get; } = children;
}

public abstract class ComponentElement(object? key) : Element(key)
{
    public abstract Type ComponentType { get; }
    /// <summary>Whether the component is marked [Memo].</summary>
    public abstract bool IsMemo { get; }
    /// <summary>By the props record's equality.</summary>
    public abstract bool HasSameProps(ComponentElement other);
    public abstract Node? Render();
}

/// <summary>Renders through a static generic call, so there is no reflection and trimming works.</summary>
public sealed class ComponentElement<TComponent, TProps>(TProps props, object? key) : ComponentElement(key)
    where TComponent : IComponent<TProps>
{
    private static readonly bool HasMemoAttribute = typeof(TComponent).IsDefined(typeof(MemoAttribute), inherit: false);

    private readonly TProps _props = props;

    public override Type ComponentType => typeof(TComponent);
    public override bool IsMemo => HasMemoAttribute;
    public override bool HasSameProps(ComponentElement other) =>
        other is ComponentElement<TComponent, TProps> same && EqualityComparer<TProps>.Default.Equals(_props, same._props);
    public override Node? Render() => TComponent.Render(_props);
}

public interface IComponent<TProps>
{
    static abstract Node? Render(TProps props);
}

public abstract record PropsBase;

[AttributeUsage(AttributeTargets.Class)]
public sealed class ComponentAttribute(string sourceFile) : Attribute
{
    public string SourceFile { get; } = sourceFile;
}
