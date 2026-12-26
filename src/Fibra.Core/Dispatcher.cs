namespace Fibra;

/// <summary>What the hooks need from the renderer. It installs one while it renders.</summary>
public interface IDispatcher
{
    /// <summary>The object that the next hook of this component keeps between renders. Created on the first render.</summary>
    T UseCell<T>(Func<IComponentInstance, T> create) where T : class;

    /// <summary>The nearest value provided for a context, or the default. The component re-renders when it changes.</summary>
    T ReadContext<T>(Type context, Func<T> defaultValue);

    /// <summary>An id that no other call returns.</summary>
    string NewId();
}

/// <summary>A component in the tree, as its hooks see it.</summary>
public interface IComponentInstance
{
    /// <summary>
    /// Must come before each change of state. Returns whether the change belongs to a transition, which can be because of
    /// the code that makes it, or because a transition renders right now.
    /// </summary>
    bool BeginUpdate();

    void RequestUpdate();

    /// <summary>Asks for a render in the next transition.</summary>
    /// <param name="finish">Called when that transition is on the page.</param>
    void RequestTransition(Action? finish);

    /// <summary>Sends an exception to the nearest ErrorBoundary.</summary>
    void ReportError(Exception error);

    /// <summary>Reports an exception without changing the page.</summary>
    void ReportUnhandled(Exception error);
}

public static class Dispatcher
{
    // Per thread, so tests that render in parallel don't see each other's renderer.
    [ThreadStatic] private static IDispatcher? _current;

    public static IDispatcher? Current { get => _current; set => _current = value; }

    internal static IDispatcher Required =>
        _current ?? throw new InvalidOperationException("Hooks can only be called while a component renders.");
}
