namespace Csx;

/// <summary>Skips re-rendering a component when its new props equal the old ones, like React.memo.</summary>
[AttributeUsage(AttributeTargets.Class)]
public sealed class MemoAttribute : Attribute;

/// <summary>What a "ref" attribute accepts. A Ref to a base type works too: Ref&lt;HtmlElement&gt; on an input.</summary>
public interface IRefTarget<in T>
{
    /// <summary>Called with the element when it mounts, and with null when it unmounts.</summary>
    void Set(T? value);
}

/// <summary>A box that keeps its value between renders. Changing it doesn't render anything.</summary>
public sealed class Ref<T>(T? initial = default) : IRefTarget<T>
{
    public T? Current { get; set; } = initial;

    void IRefTarget<T>.Set(T? value) => Current = value;
}

internal sealed class MemoCell<T>(T value, Deps deps)
{
    public T Value { get; private set; } = value;

    public T Update(Func<T> compute, Deps next)
    {
        if (next.IsSameAs(deps)) return Value;
        deps = next;
        return Value = compute();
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

    /// <summary>Reads a value that lives outside CSX, and re-renders when it changes.</summary>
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
                if (!EqualityComparer<T>.Default.Equals(read(), last)) setVersion.Update(v => v + 1);
            }
            Check(); // It may have changed since the render.
            return subscribe(Check);
        }, [subscribe]);
        return value;
    }
}
