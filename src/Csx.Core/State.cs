namespace Csx;

public delegate void Setter<T>(T value);

/// <summary>One piece of hook state. Setters are delegates bound to their cell, which is how Update finds it.</summary>
public sealed class StateCell<T>(T initial, Action changed)
{
    public T Value { get; private set; } = initial;

    public void Set(T value)
    {
        if (EqualityComparer<T>.Default.Equals(Value, value)) return;
        // Tell the renderer first: it refuses changes made while rendering.
        changed();
        Value = value;
    }
}

/// <summary>The hook implementation a renderer installs while it renders.</summary>
public interface IDispatcher
{
    (T value, Setter<T> set) UseState<T>(T initial);
}

public static class Dispatcher
{
    // Per thread, so tests that render in parallel don't see each other's renderer.
    [ThreadStatic] private static IDispatcher? _current;

    public static IDispatcher? Current { get => _current; set => _current = value; }
}

/// <summary>The hooks. The spike has only UseState.</summary>
public static class State
{
    public static (T value, Setter<T> set) UseState<T>(T initial) =>
        (Dispatcher.Current ?? throw new InvalidOperationException("Hooks can only be called while a component renders."))
            .UseState(initial);
}

public static class SetterExtensions
{
    /// <summary>Sets the state from its latest value.</summary>
    public static void Update<T>(this Setter<T> setter, Func<T, T> updater)
    {
        if (setter.Target is not StateCell<T> cell)
            throw new InvalidOperationException("Update only works on a setter returned by UseState.");
        cell.Set(updater(cell.Value));
    }
}
