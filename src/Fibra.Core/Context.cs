namespace Fibra;

/// <summary>
/// The base of a context (spec 4.5): a partial class with a static "Default". The generator adds "Create", which
/// &lt;ThemeContext value={…}&gt; lowers to, and the hook "Use".
/// </summary>
public abstract class Context<T>;

public static class Context
{
    /// <summary>For generated code. Components call "Use" on the context instead.</summary>
    public static T Read<T>(Type context, Func<T> defaultValue) => Dispatcher.Required.ReadContext(context, defaultValue);
}

/// <summary>Provides a context's value to everything below it.</summary>
public abstract class ContextElement(Type context, Children children, object? key) : Element(key)
{
    public Type Context { get; } = context;
    public Children Children { get; } = children;
    public abstract bool HasSameValue(ContextElement other);
}

public sealed class ContextElement<T>(Type context, T value, Children children, object? key) : ContextElement(context, children, key)
{
    public T Value { get; } = value;
    public override bool HasSameValue(ContextElement other) =>
        other is ContextElement<T> same && EqualityComparer<T>.Default.Equals(Value, same.Value);
}
