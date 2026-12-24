namespace Csx;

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
    public abstract Node? Render();
}

/// <summary>Renders through a static generic call, so there is no reflection and trimming works.</summary>
public sealed class ComponentElement<TComponent, TProps>(TProps props, object? key) : ComponentElement(key)
    where TComponent : IComponent<TProps>
{
    public override Type ComponentType => typeof(TComponent);
    public override Node? Render() => TComponent.Render(props);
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
