namespace Csx;

/// <summary>Starts a transition: the state that the action sets may take its time to reach the page.</summary>
public delegate void TransitionStarter(Action action);

/// <summary>Whether the code that runs now is part of a transition. Follows it through its awaits.</summary>
internal static class TransitionScope
{
    private static readonly AsyncLocal<bool> Scope = new();

    public static bool IsCurrent => Scope.Value;

    public static void Run(bool isTransition, Action action)
    {
        var outer = Scope.Value;
        Scope.Value = isTransition;
        try { action(); }
        finally { Scope.Value = outer; }
    }

    // .NET undoes the change of the scope for the caller, because this method is async.
    public static async Task RunAsync(Func<Task> action)
    {
        Scope.Value = true;
        await action();
    }
}

/// <summary>Knows whether the transitions that a component started are done.</summary>
internal sealed class TransitionCell
{
    private readonly StateCell<bool> _isPending;
    private readonly IComponentInstance _component;
    private int _running;

    public TransitionCell(IComponentInstance component)
    {
        _component = component;
        _isPending = new(false, component);
        Starter = Start;
    }

    public bool IsPending => _isPending.Value;
    public TransitionStarter Starter { get; }

    private void Start(Action action)
    {
        Show();
        try { TransitionScope.Run(true, action); }
        finally { HideWithTransition(); }
    }

    public async void StartAsync(Func<Task> action)
    {
        _running++;
        Show();
        try { await TransitionScope.RunAsync(action); }
        catch (Exception error) { _component.ReportError(error); }
        _running--;
        HideWithTransition();
    }

    // At once, also inside another transition.
    private void Show() => TransitionScope.Run(false, () => _isPending.Set(true));

    /// <summary>As a part of the transition, so it reaches the page together with the rest.</summary>
    private void HideWithTransition()
    {
        if (_running == 0) TransitionScope.Run(true, () => _isPending.Set(false));
    }
}

/// <summary>Holds on to a value until a transition has rendered with the next one.</summary>
internal sealed class DeferredCell<T>(T initial, IComponentInstance component)
{
    private readonly Journaled<(T Value, bool HasRendered)> _state = new((initial, false));

    public T Next(T value)
    {
        var (last, hasRendered) = _state.State;
        if (!hasRendered) _state.Edit().HasRendered = true;
        if (EqualityComparer<T>.Default.Equals(last, value)) return last;
        // On the first render, the value to start with also counts in a transition.
        if (Journal.Current is not null && hasRendered) return _state.Edit().Value = value;
        component.RequestTransition(null);
        return last;
    }
}

public static partial class State
{
    /// <summary>
    /// For updates that take long to render, such as a new filter for a long list. The page stays usable while they
    /// render, and starts over when something else changes. Returns whether a transition is still going on, and the function that starts one.
    /// </summary>
    public static (bool isPending, TransitionStarter startTransition) UseTransition()
    {
        var cell = Dispatcher.Required.UseCell(component => new TransitionCell(component));
        return (cell.IsPending, cell.Starter);
    }

    /// <summary>Like the function from UseTransition, for code outside of components.</summary>
    public static void StartTransition(Action action) => TransitionScope.Run(true, action);

    /// <summary>
    /// Returns the previous value first, and renders again with the new one in a transition. Give it to a slow part of
    /// the page, so that the rest doesn't wait for that part.
    /// </summary>
    public static T UseDeferredValue<T>(T value) => UseDeferredValue(value, value);

    /// <param name="initial">For the first render, when there's no previous value.</param>
    public static T UseDeferredValue<T>(T value, T initial) =>
        Dispatcher.Required.UseCell(component => new DeferredCell<T>(initial, component)).Next(value);
}

public static class TransitionExtensions
{
    /// <summary>A transition that waits for something. It's pending until the task is done. Exceptions go to the nearest ErrorBoundary.</summary>
    public static void Async(this TransitionStarter starter, Func<Task> action)
    {
        if (starter.Target is not TransitionCell cell)
            throw new InvalidOperationException("Async only works on the function returned by UseTransition.");
        cell.StartAsync(action);
    }
}
