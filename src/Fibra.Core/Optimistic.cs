using System.Collections.Immutable;

namespace Fibra;

/// <summary>The temporary updates behind UseOptimistic. Each stays until the action that made it is done.</summary>
internal sealed class OptimisticCell<T, TUpdate>
{
    private sealed record Entry(TUpdate Update);

    private readonly StateCell<ImmutableList<Entry>> _entries;
    private readonly MemoCell<T> _shown;

    public OptimisticCell(T value, IComponentInstance component)
    {
        _entries = new([], component);
        _shown = new(value, [value, _entries.Value]);
        Add = AddEntry;
    }

    public Action<TUpdate> Add { get; }

    /// <summary>The value with the updates. The same object until one of them changes, because deps and [Memo] compare it.</summary>
    public T Show(T value, Func<T, TUpdate, T> apply)
    {
        var entries = _entries.Value;
        return _shown.Update(() => entries.Aggregate(value, (shown, entry) => apply(shown, entry.Update)), [value, entries]);
    }

    private void AddEntry(TUpdate update)
    {
        // By reference, because two updates can be equal.
        var entry = new Entry(update);
        if (TransitionScope.Current?.AtEnd(() => _entries.Update(all => all.Remove(entry, ReferenceEqualityComparer.Instance))) != true)
            throw new InvalidOperationException("An optimistic value lasts as long as the action that shows it, and no action is running. Show it in an async form action, in the action of UseActionState, or in startTransition.Async(…).");
        // At once. Only its end is a part of the transition.
        TransitionScope.Run(false, () => _entries.Update(all => all.Add(entry)));
    }
}

public static partial class State
{
    /// <summary>
    /// Shows a change before the server has confirmed it. It lasts until the async action that shows it is done, and
    /// goes away together with the arrival of what that action set. So after a failure, the old value is back.
    /// </summary>
    /// <param name="value">The real value.</param>
    /// <param name="apply">Returns the value with an update in it. It must be pure, and runs again when the real value changes.</param>
    /// <returns>What to show, and the function that adds an update. Only call it in an async action.</returns>
    public static (T shown, Action<TUpdate> show) UseOptimistic<T, TUpdate>(T value, Func<T, TUpdate, T> apply)
    {
        var cell = Dispatcher.Required.UseCell(component => new OptimisticCell<T, TUpdate>(value, component));
        return (cell.Show(value, apply), cell.Add);
    }

    /// <summary>For a value that is replaced as a whole.</summary>
    /// <inheritdoc cref="UseOptimistic{T, TUpdate}(T, Func{T, TUpdate, T})"/>
    public static (T shown, Action<T> show) UseOptimistic<T>(T value) => UseOptimistic<T, T>(value, (_, next) => next);
}
