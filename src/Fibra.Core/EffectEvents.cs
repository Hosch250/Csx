namespace Fibra;

/// <summary>Keeps the callback of the latest render behind a function that never changes.</summary>
internal sealed class EffectEventCell<TDelegate> where TDelegate : Delegate
{
    private readonly Journaled<(TDelegate Callback, bool _)> _latest;

    /// <param name="forward">Makes the function. It gets another one that returns the latest callback.</param>
    public EffectEventCell(TDelegate callback, Func<Func<TDelegate>, TDelegate> forward)
    {
        _latest = new((callback, false));
        Function = forward(GetLatest);
    }

    public TDelegate Function { get; }

    public void Update(TDelegate callback) => _latest.Edit().Callback = callback;

    private TDelegate GetLatest() => Dispatcher.Current is null ? _latest.State.Callback
        : throw new InvalidOperationException("The function from UseEffectEvent can't be called while a component renders. Call it in an effect or an event handler.");
}

// One for each shape, because making a function of any delegate type needs reflection, which trimming breaks.
public static partial class State
{
    /// <summary>
    /// For the part of an effect that needs the latest props and state, but must not start the effect again when they
    /// change. Returns a function that stays the same and calls the callback of the latest render. Leave it out of the deps.
    /// </summary>
    public static Action UseEffectEvent(Action callback) => UseLatest(callback, latest => () => latest()());

    /// <inheritdoc cref="UseEffectEvent(Action)"/>
    public static Action<T> UseEffectEvent<T>(Action<T> callback) => UseLatest(callback, latest => value => latest()(value));

    /// <inheritdoc cref="UseEffectEvent(Action)"/>
    public static Action<T1, T2> UseEffectEvent<T1, T2>(Action<T1, T2> callback) => UseLatest(callback, latest => (first, second) => latest()(first, second));

    /// <inheritdoc cref="UseEffectEvent(Action)"/>
    public static Func<TResult> UseEffectEvent<TResult>(Func<TResult> callback) => UseLatest(callback, latest => () => latest()());

    /// <inheritdoc cref="UseEffectEvent(Action)"/>
    public static Func<T, TResult> UseEffectEvent<T, TResult>(Func<T, TResult> callback) => UseLatest(callback, latest => value => latest()(value));

    /// <inheritdoc cref="UseEffectEvent(Action)"/>
    public static Func<T1, T2, TResult> UseEffectEvent<T1, T2, TResult>(Func<T1, T2, TResult> callback) =>
        UseLatest(callback, latest => (first, second) => latest()(first, second));

    private static TDelegate UseLatest<TDelegate>(TDelegate callback, Func<Func<TDelegate>, TDelegate> forward) where TDelegate : Delegate
    {
        var cell = Dispatcher.Required.UseCell(_ => new EffectEventCell<TDelegate>(callback, forward));
        cell.Update(callback);
        return cell.Function;
    }
}
