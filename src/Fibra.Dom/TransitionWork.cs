namespace Fibra;

/// <summary>
/// Renders what transitions changed, all of them together, in slices between which the browser can do other things.
/// When something urgent changes, the render so far is thrown away and starts over after it.
/// </summary>
internal sealed class TransitionWork(TreeRenderer renderer, IDomHost host)
{
    /// <summary>Short enough that the page still answers at once.</summary>
    private static readonly TimeSpan Slice = TimeSpan.FromMilliseconds(5);
    /// <summary>After this, it renders without pauses, or a page that always changes would never show it.</summary>
    private static readonly TimeSpan MaxDelay = TimeSpan.FromSeconds(5);

    /// <summary>The components to render in the next transition.</summary>
    private readonly HashSet<Fiber> _waiting = [];
    /// <summary>Those that the current one renders.</summary>
    private readonly HashSet<Fiber> _rendering = [];
    private readonly HashSet<Action> _finish = [];
    private readonly Dictionary<LazyAssembly, Task> _loads = [];

    private Journal? _journal;
    private TimeSpan? _start;
    private bool _waitsForCode;

    /// <summary>What to do once the current render is on the page.</summary>
    public List<Action> AfterCommit { get; } = [];

    public bool IsScheduled { get; set; }
    /// <summary>Whether there's an unfinished render. Then nothing urgent is waiting, because that would have discarded it.</summary>
    public bool HasStarted => _journal is not null;
    private bool IsRenderingNow => _journal is not null && Journal.Current == _journal;

    public void Add(Fiber fiber, Action? finish)
    {
        Discard();
        _waiting.Add(fiber);
        if (finish is not null) _finish.Add(finish);
        _waitsForCode = false;
    }

    /// <summary>Tries again after code has loaded, or after the page has changed.</summary>
    public void Retry()
    {
        _waitsForCode = false;
        Schedule();
    }

    public void Schedule()
    {
        if (IsScheduled || _waitsForCode || _waiting.Count + _rendering.Count + _finish.Count == 0) return;
        IsScheduled = true;
        host.ScheduleTransition();
    }

    /// <summary>Hides the unfinished render from the app's code, which is about to run.</summary>
    public void Park()
    {
        if (!IsRenderingNow) _journal?.Park();
    }

    /// <summary>Throws the unfinished render away, because the tree is about to change.</summary>
    public void Discard()
    {
        if (_journal is null || IsRenderingNow) return;
        _journal.Discard();
        _journal = null;
        AfterCommit.Clear();
        _waiting.UnionWith(_rendering);
        _rendering.Clear();
    }

    /// <summary>Renders for a while. Returns whether the result can go to the page.</summary>
    public bool Render()
    {
        var isNew = _journal is null;
        _journal ??= new();
        _journal.Resume();
        Journal.Current = _journal;
        try
        {
            if (isNew) Start();
            var now = host.Now;
            _start ??= now;
            var isLate = now - _start > MaxDelay;
            if (!renderer.Run(isLate ? null : () => host.Now - now >= Slice)) return false;
        }
        finally { Journal.Current = null; }
        return true;
    }

    private void Start()
    {
        _rendering.UnionWith(_waiting);
        _waiting.Clear();
        _rendering.RemoveWhere(fiber => fiber.IsRemoved);
        foreach (var fiber in _rendering) fiber.MarkDirty();
        renderer.Start(all: false);
    }

    /// <summary>Drops the finished render. The page stays as it is until the missing code has loaded.</summary>
    public void WaitForCode()
    {
        Discard();
        _waitsForCode = true;
        _start = null;
    }

    /// <summary>Makes the finished render the current state.</summary>
    public void Finish()
    {
        _journal?.Forget();
        _journal = null;
        _start = null;
        _rendering.Clear();
        _loads.Clear();
        foreach (var finish in _finish) finish();
        _finish.Clear();
    }

    /// <summary>
    /// Loads a lazy component's code. A transition that waited for it renders the component as a new one, which must not
    /// load failed code again and again.
    /// </summary>
    public Task Load(LazyAssembly assembly)
    {
        if (!IsRenderingNow) return assembly.LoadAsync();
        if (!_loads.TryGetValue(assembly, out var load)) _loads[assembly] = load = assembly.LoadAsync();
        return load;
    }
}
