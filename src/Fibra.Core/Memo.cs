namespace Fibra;

/// <summary>Skips re-rendering a component when its new props equal the old ones, like React.memo.</summary>
[AttributeUsage(AttributeTargets.Class)]
public sealed class MemoAttribute : Attribute;

/// <summary>What a "ref" attribute accepts. A Ref to a base type works too: Ref&lt;HtmlElement&gt; on an input.</summary>
public interface IRefTarget<in T>
{
    /// <summary>Called with the element when it mounts. Returns what to run when it unmounts, or null for nothing.</summary>
    Action? Attach(T value);
}

/// <summary>A box that keeps its value between renders. Changing it doesn't render anything.</summary>
public sealed class Ref<T>(T? initial = default) : IRefTarget<T>
{
    public T? Current { get; set; } = initial;

    Action? IRefTarget<T>.Attach(T value)
    {
        Current = value;
        return () => Current = default;
    }
}

internal sealed class MemoCell<T>(T value, Deps deps)
{
    private readonly Journaled<(T Value, Deps Deps)> _state = new((value, deps));

    public T Value => _state.State.Value;

    public T Update(Func<T> compute, Deps next)
    {
        if (next.IsSameAs(_state.State.Deps)) return Value;
        _state.Edit() = (compute(), next);
        return Value;
    }
}

public static partial class State
{
    /// <summary>Computes a value again only when the deps change.</summary>
    public static T UseMemo<T>(Func<T> compute, Deps deps)
    {
        var isNew = false;
        var cell = Dispatcher.Required.UseCell(_ => { isNew = true; return new MemoCell<T>(compute(), deps); });
        return isNew ? cell.Value : cell.Update(compute, deps);
    }

    /// <summary>Returns the same delegate until the deps change.</summary>
    public static TDelegate UseCallback<TDelegate>(TDelegate callback, Deps deps) where TDelegate : Delegate =>
        UseMemo(() => callback, deps);

    public static Ref<T> UseRef<T>(T? initial = default) => Dispatcher.Required.UseCell(_ => new Ref<T>(initial));

    /// <summary>An id that stays the same between renders, for attributes such as htmlFor.</summary>
    public static string UseId()
    {
        var dispatcher = Dispatcher.Required;
        return dispatcher.UseCell(_ => dispatcher.NewId());
    }

    /// <summary>Reads a value that lives outside Fibra, and re-renders when it changes.</summary>
    /// <param name="subscribe">Gets a callback to call on each change, and returns the action that unsubscribes.</param>
    public static T UseSyncExternalStore<T>(Func<Action, Action> subscribe, Func<T> getSnapshot)
    {
        var (_, setVersion) = UseState(0);
        var latest = UseRef<(Func<T> Read, T Value)>();
        var value = getSnapshot();
        UseLayoutEffect(() => { latest.Current = (getSnapshot, value); }, Deps.None);
        UseEffect(() =>
        {
            void Check()
            {
                var (read, last) = latest.Current;
                if (EqualityComparer<T>.Default.Equals(read(), last)) return;
                // At once, also from a transition: components that read the store must not show different values of it.
                TransitionScope.Run(false, () => setVersion.Update(v => v + 1));
            }
            Check(); // It may have changed since the render.
            return subscribe(Check);
        }, [subscribe]);
        return value;
    }
}
