using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace Csx;

public delegate void Setter<T>(T value);

/// <summary>One piece of hook state. Setters are delegates bound to their cell, which is how Update finds it.</summary>
public sealed class StateCell<T>(T initial, IComponentInstance component)
{
    private Setter<T>? _setter;

    public T Value { get; private set; } = initial;
    public Setter<T> Setter => _setter ??= Set;
    /// <summary>The one from the latest render. Null for C# equality.</summary>
    internal IEqualityComparer<T>? Comparer { get; set; }

    public void Set(T value)
    {
        if ((Comparer ?? EqualityComparer<T>.Default).Equals(Value, value)) return;
        Value = value;
        component.RequestUpdate();
    }
}

/// <summary>State that changes only through a reducer.</summary>
internal sealed class ReducerCell<TState, TAction>
{
    private readonly StateCell<TState> _state;

    public ReducerCell(TState initial, IComponentInstance component)
    {
        _state = new(initial, component);
        Dispatch = action => _state.Set(Reducer(_state.Value, action));
    }

    public TState State => _state.Value;
    public IEqualityComparer<TState>? Comparer { set => _state.Comparer = value; }
    /// <summary>The one from the latest render.</summary>
    public Func<TState, TAction, TState> Reducer { get; set; } = (state, _) => state;
    public Action<TAction> Dispatch { get; }
}

/// <summary>A type without values, so that only a literal null converts to it.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public sealed class NullLiteral
{
    private NullLiteral() { }
}

/// <summary>The hooks (spec 4.1).</summary>
public static partial class State
{
    /// <param name="comparer">Decides whether a new value is a change, which renders the component. Without one, C# equality does.</param>
    public static (T value, Setter<T> set) UseState<T>(T initial, IEqualityComparer<T>? comparer = null) => UseState(() => initial, comparer);

    /// <summary>State whose first value is only computed on the first render.</summary>
    /// <param name="comparer">Decides whether a new value is a change, which renders the component. Without one, C# equality does.</param>
    public static (T value, Setter<T> set) UseState<T>(Func<T> initial, IEqualityComparer<T>? comparer = null)
    {
        var cell = Dispatcher.Required.UseCell(component => new StateCell<T>(initial(), component));
        cell.Comparer = comparer;
        return (cell.Value, cell.Setter);
    }

    /// <summary>For UseState&lt;string?&gt;(null), which would be ambiguous between the other two.</summary>
    [EditorBrowsable(EditorBrowsableState.Never), OverloadResolutionPriority(1)]
    public static (T value, Setter<T> set) UseState<T>(NullLiteral? initial, IEqualityComparer<T>? comparer = null) => UseState<T>(() => default!, comparer);

    /// <param name="comparer">Decides whether a new state is a change, which renders the component. Without one, C# equality does.</param>
    public static (TState state, Action<TAction> dispatch) UseReducer<TState, TAction>(
        Func<TState, TAction, TState> reducer, TState initial, IEqualityComparer<TState>? comparer = null)
    {
        var cell = Dispatcher.Required.UseCell(component => new ReducerCell<TState, TAction>(initial, component));
        cell.Reducer = reducer;
        cell.Comparer = comparer;
        return (cell.State, cell.Dispatch);
    }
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
