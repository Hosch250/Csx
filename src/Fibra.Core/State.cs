using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace Fibra;

public delegate void Setter<T>(T value);

/// <summary>
/// One piece of hook state. Setters are delegates bound to their cell, which is how Update finds it. While transitions
/// are pending there are two values: one without what they set, for urgent renders, and one with all updates in order.
/// </summary>
public sealed class StateCell<T>
{
    private readonly IComponentInstance _component;
    private readonly Action _finish;
    private readonly Journaled<(IEqualityComparer<T>? Value, bool _)> _comparer = new(default);
    private Setter<T>? _setter;
    private T _urgent;
    private T _latest;
    private bool _hasPending;

    public StateCell(T initial, IComponentInstance component)
    {
        _component = component;
        _finish = Finish;
        _urgent = _latest = initial;
    }

    /// <summary>What the current render has to show.</summary>
    public T Value => Journal.Current is null ? _urgent : _latest;
    public Setter<T> Setter => _setter ??= Set;
    /// <summary>The one from the latest render. Null for C# equality.</summary>
    internal IEqualityComparer<T>? Comparer
    {
        get => _comparer.State.Value;
        set { if (value != Comparer) _comparer.Edit().Value = value; }
    }

    public void Set(T value) => Update(_ => value);

    internal void Update(Func<T, T> updater)
    {
        if (_component.BeginUpdate()) UpdateInTransition(updater);
        else UpdateNow(updater);
    }

    private void UpdateNow(Func<T, T> updater)
    {
        var next = updater(_urgent);
        // One object with changes in it must not get them twice.
        var latest = !_hasPending || IsSameObject(_urgent, _latest) ? next : updater(_latest);
        var (isChanged, isLatestChanged) = (IsChange(_urgent, next), _hasPending && IsChange(_latest, latest));
        if (isChanged) _urgent = next;
        if (isLatestChanged || (isChanged && !_hasPending)) _latest = latest;

        if (isLatestChanged) _component.RequestTransition(_finish);
        if (isChanged) _component.RequestUpdate();
    }

    private void UpdateInTransition(Func<T, T> updater)
    {
        var next = updater(_latest);
        if (!IsChange(_latest, next)) return;
        _latest = next;
        _hasPending = true;
        _component.RequestTransition(_finish);
    }

    /// <summary>The transitions are on the page, so there's one value again.</summary>
    private void Finish()
    {
        _urgent = _latest;
        _hasPending = false;
    }

    private bool IsChange(T old, T next) => !(Comparer ?? EqualityComparer<T>.Default).Equals(old, next);
    private static bool IsSameObject(T first, T second) => !typeof(T).IsValueType && ReferenceEquals(first, second);
}

/// <summary>State that changes only through a reducer.</summary>
internal sealed class ReducerCell<TState, TAction>
{
    private readonly StateCell<TState> _state;
    private readonly Journaled<(Func<TState, TAction, TState> Value, bool _)> _reducer = new(((state, _) => state, false));

    public ReducerCell(TState initial, IComponentInstance component)
    {
        _state = new(initial, component);
        Dispatch = action => _state.Update(state => Reducer(state, action));
    }

    public TState State => _state.Value;
    public IEqualityComparer<TState>? Comparer { set => _state.Comparer = value; }
    /// <summary>The one from the latest render.</summary>
    public Func<TState, TAction, TState> Reducer { get => _reducer.State.Value; set => _reducer.Edit().Value = value; }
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
        cell.Update(updater);
    }
}
