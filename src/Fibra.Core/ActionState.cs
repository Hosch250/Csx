namespace Fibra;

/// <summary>The state behind UseActionState. Its actions run one after another.</summary>
internal sealed class ActionStateCell<TState, TInput>
{
    private readonly IComponentInstance _component;
    private readonly StateCell<TState> _state;
    private readonly StateCell<bool> _isPending;
    private readonly Journaled<(Func<TState, TInput, Task<TState>> Value, bool _)> _action;

    /// <summary>What the next action gets, which may not be on the page yet.</summary>
    private TState _last;
    private Task _queue = Task.CompletedTask;
    private int _waiting;
    private bool _hasFailed;

    public ActionStateCell(Func<TState, TInput, Task<TState>> action, TState initial, IComponentInstance component)
    {
        _component = component;
        _state = new(initial, component);
        _isPending = new(false, component);
        _action = new((action, false));
        _last = initial;
        Run = Enqueue;
    }

    public TState State => _state.Value;
    public bool IsPending => _isPending.Value;
    public Func<TInput, Task> Run { get; }
    /// <summary>The one from the latest render.</summary>
    public Func<TState, TInput, Task<TState>> Action { set => _action.Edit().Value = value; }

    private Task Enqueue(TInput input)
    {
        _waiting++;
        // At once, also inside a transition.
        TransitionScope.Run(false, () => _isPending.Set(true));
        return _queue = RunAfter(_queue, _action.State.Value, input);
    }

    /// <summary>Never throws, so the one after it can wait for it.</summary>
    private async Task RunAfter(Task previous, Func<TState, TInput, Task<TState>> action, TInput input)
    {
        await previous;
        try
        {
            // The error has replaced the component, so what waited for the failed action isn't wanted anymore.
            if (!_hasFailed) await TransitionScope.RunAsync(async () => _state.Set(_last = await action(_last, input)));
        }
        catch (Exception error)
        {
            _hasFailed = true;
            _component.ReportError(error);
        }
        // As a part of the transition, so it reaches the page together with the state.
        if (--_waiting == 0) TransitionScope.Run(true, () => _isPending.Set(false));
    }
}

public static partial class State
{
    /// <summary>
    /// State that is the result of the last action, such as the error that a server returned for a form. Give the
    /// function to a form's action, or call it.
    /// </summary>
    /// <param name="action">
    /// Gets the last state and the input, and returns the next state. It runs as a transition. When it's called again
    /// before it's done, that call waits. Its exceptions go to the nearest ErrorBoundary.
    /// </param>
    /// <returns>The state, the function that runs the action, and whether one is running or waiting.</returns>
    public static (TState state, Func<TInput, Task> run, bool isPending) UseActionState<TState, TInput>(
        Func<TState, TInput, Task<TState>> action, TState initial)
    {
        var cell = Dispatcher.Required.UseCell(component => new ActionStateCell<TState, TInput>(action, initial, component));
        cell.Action = action;
        return (cell.State, cell.Run, cell.IsPending);
    }
}
