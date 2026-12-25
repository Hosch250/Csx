namespace Fibra;

/// <summary>Whether the code that runs now is part of a transition. Follows it through its awaits.</summary>
internal static class TransitionScope
{
    private static readonly AsyncLocal<TransitionAction?> Scope = new();

    /// <summary>The action that the code belongs to, or null outside of transitions.</summary>
    public static TransitionAction? Current => Scope.Value;
    public static bool IsCurrent => Current is not null;

    /// <summary>Inside another transition, the action becomes a part of that one.</summary>
    public static void Run(bool isTransition, Action action)
    {
        var outer = Scope.Value;
        var own = isTransition && outer is null ? new TransitionAction() : null;
        Scope.Value = isTransition ? outer ?? own : null;
        try { action(); }
        finally
        {
            own?.End();
            Scope.Value = outer;
        }
    }

    // .NET undoes the change of the scope for the caller, because this method is async.
    public static async Task RunAsync(Func<Task> action)
    {
        var own = new TransitionAction();
        Scope.Value = own;
        try { await action(); }
        finally { own.End(); }
    }
}

/// <summary>One function that runs as a transition.</summary>
internal sealed class TransitionAction
{
    private List<Action>? _atEnd = [];

    /// <summary>Has the callback run when the action is done, also when it failed. What it sets belongs to the transition.</summary>
    /// <returns>False when the action is done already.</returns>
    public bool AtEnd(Action callback)
    {
        _atEnd?.Add(callback);
        return _atEnd is not null;
    }

    public void End()
    {
        var callbacks = _atEnd ?? [];
        _atEnd = null;
        foreach (var callback in callbacks) callback();
    }
}
