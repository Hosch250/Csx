namespace Fibra;

/// <summary>
/// What a transition has changed so far. It renders in pieces, and the page must look finished to the app's code in
/// between, so each object saves its old state here before its first change. The two can then be exchanged.
/// </summary>
internal sealed class Journal
{
    [ThreadStatic] private static Journal? _current;
    /// <summary>How many threads render a transition. Reading a thread's own field is slow, and urgent rendering asks all the time.</summary>
    private static int _rendering;

    private readonly List<ISavedState> _saved = [];
    private readonly List<IDiscardable> _created = [];
    private bool _isParked;

    /// <summary>The one of the transition that renders right now. Null in urgent rendering, and outside of rendering.</summary>
    public static Journal? Current
    {
        get => _rendering == 0 ? null : _current;
        set
        {
            if (_current is null && value is not null) Interlocked.Increment(ref _rendering);
            else if (_current is not null && value is null) Interlocked.Decrement(ref _rendering);
            _current = value;
        }
    }

    public void Save(ISavedState state) => _saved.Add(state);
    public void AddCreated(IDiscardable created) => _created.Add(created);

    /// <summary>Puts the old state back for a while.</summary>
    public void Park() => Exchange(park: true);
    public void Resume() => Exchange(park: false);

    /// <summary>Puts the old state back for good.</summary>
    public void Discard()
    {
        Park();
        foreach (var created in _created) created.Discard();
        Forget();
    }

    /// <summary>Frees the old state. Objects keep a reference to the last journal that they were in.</summary>
    public void Forget()
    {
        _saved.Clear();
        _created.Clear();
    }

    private void Exchange(bool park)
    {
        if (_isParked == park) return;
        _isParked = park;
        foreach (var state in _saved) state.Exchange();
    }
}

internal interface ISavedState
{
    void Exchange();
}

/// <summary>Something that a transition created, and that is useless when the transition starts over.</summary>
internal interface IDiscardable
{
    void Discard();
}

/// <summary>State that rendering changes, and that a transition may have to take back.</summary>
internal class Journaled<T>(T initial) where T : struct
{
    private T _state = initial;
    private Journal? _savedIn;

    public ref readonly T State => ref _state;

    /// <summary>The state, for a change.</summary>
    public ref T Edit()
    {
        if (Journal.Current is { } journal) SaveTo(journal);
        return ref _state;
    }

    // Not in Edit, so that Edit stays small enough to be inlined.
    private void SaveTo(Journal journal)
    {
        if (_savedIn == journal) return;
        _savedIn = journal;
        journal.Save(new Saved(this, _state));
    }

    private sealed class Saved(Journaled<T> owner, T state) : ISavedState
    {
        private T _other = state;
        public void Exchange() => (owner._state, _other) = (_other, owner._state);
    }
}
