using Fibra.Browser;

namespace Fibra;

/// <summary>A tree of components in one place on the page: schedules rendering, commits and effects (spec 7).</summary>
public sealed partial class Root
{
    private const int MaxNestedUpdates = 50;

    private readonly IDomHost _host;
    private readonly DomBuffer _buffer = new();
    private readonly EffectQueue _effects;
    private readonly TreeRenderer _renderer;
    private readonly TransitionWork _transition;
    private readonly Committer _committer;
    private readonly EventDispatcher _events;
    private readonly FormSubmitter _forms;
    private readonly Fiber _tree;
    private readonly List<Action> _afterCommit = [];
    private readonly HashSet<Fiber> _formsToReset = [];

    private bool _renderAll;
    private bool _isFlushing;
    private bool _isBatching;
    private bool _isFlushScheduled;
    private bool _hasWarnedAboutSuspense;
    private Exception? _failure;
    private static int _lastId;

    internal Root(IDomHost host)
    {
        _host = host;
        _effects = new(this);
        _tree = new(this, FiberKind.Root, null, null, null) { Pending = Array.Empty<Node?>() };
        _renderer = new(this, _tree);
        _transition = new(_renderer, host);
        _committer = new(this, _buffer, _effects);
        _events = new(this);
        _forms = new(this);
        MissingKeys = new(this);
        Culture.Changed += OnCultureChanged;
    }

    /// <summary>Raised for exceptions in event handlers and cancelled effects, and for others that no ErrorBoundary caught.</summary>
    public event Action<Exception>? UnhandledError;

    /// <summary>For lazy components outside every Suspense.</summary>
    internal SuspenseState Suspense { get; } = new();
    internal MissingKeyWarnings MissingKeys { get; }

    public void Render(Node? tree)
    {
        _transition.Discard();
        _tree.Pending = new[] { tree };
        _tree.IsDirty = true;
        Flush();
    }

    /// <summary>Removes everything, and runs the cleanups.</summary>
    public void Unmount()
    {
        Render(null);
        _effects.Flush();
        Culture.Changed -= OnCultureChanged;
    }

    private void OnCultureChanged()
    {
        _renderAll = true;
        RequestFlush();
    }

    /// <inheritdoc cref="IComponentInstance.BeginUpdate"/>
    internal bool BeginUpdate()
    {
        if (Journal.Current is not null) return true;
        _transition.Park();
        return TransitionScope.IsCurrent;
    }

    internal void RequestUpdate(Fiber fiber)
    {
        _transition.Park();
        if (fiber.IsRemoved) return;
        if (_renderer.IsRendering(fiber))
        {
            fiber.IsDirty = true; // HookDispatcher renders it again right away
            return;
        }
        _transition.Discard();
        fiber.MarkDirty();
        RequestFlush();
    }

    internal void RequestTransition(Fiber fiber, Action? finish)
    {
        _transition.Park();
        if (fiber.IsRemoved) return;
        _transition.Add(fiber, finish);
        // A component that sets its own state while it renders in a transition renders again at once.
        if (finish is not null && Journal.Current is not null && _renderer.IsRendering(fiber)) fiber.IsDirty = true;
        if (!_isFlushing) _transition.Schedule();
    }

    internal void RetryTransition() => _transition.Retry();
    internal Task Load(LazyAssembly assembly) => _transition.Load(assembly);

    private void RequestFlush()
    {
        if (_isFlushing || _isBatching || _isFlushScheduled) return;
        _isFlushScheduled = true;
        _host.ScheduleFlush();
    }

    /// <summary>Runs the waiting effects, and renders what changed.</summary>
    internal void Flush() => Work(() =>
    {
        _isFlushScheduled = false;
        _transition.Park();
        _effects.Flush();
        RenderChanges();
        ResetForms();
    });

    /// <summary>Renders a part of what transitions changed, and commits once all of it is there.</summary>
    internal void ContinueTransition() => Work(() =>
    {
        _transition.IsScheduled = false;
        if (!_transition.HasStarted || _renderAll)
        {
            _transition.Discard();
            _effects.Flush();
            RenderChanges();
            // A transition keeps a copy of the effects' state, so none may be waiting. This comes back when they have run.
            if (!_effects.IsEmpty) return;
        }

        var isDone = false;
        try { isDone = _transition.Render(); }
        catch (Exception error) { _failure = error; }
        if (!isDone && _failure is null) return;
        if (_failure is null && (_renderer.WouldHideContent || Suspense.IsWaiting))
        {
            _transition.WaitForCode();
            return;
        }

        _afterCommit.AddRange(_transition.AfterCommit);
        _transition.AfterCommit.Clear();
        _transition.Finish();
        Commit();
        if (_tree.HasDirtyDescendant) _effects.Flush();
        RenderChanges();
        ResetForms();
    });

    private void Work(Action action)
    {
        if (_isFlushing) return;
        _isFlushing = true;
        Culture.Apply();
        try
        {
            // Rendering and effects don't belong to the transition that the caller may be in.
            if (TransitionScope.IsCurrent) TransitionScope.Run(false, action);
            else action();
        }
        finally { _isFlushing = false; }
        if (!_effects.IsEmpty) _host.ScheduleEffects();
        _transition.Schedule();
    }

    private void RenderChanges()
    {
        for (var i = 0; _tree.IsDirty || _tree.HasDirtyDescendant || _renderAll || _failure is not null; i++)
        {
            if (i == MaxNestedUpdates)
                _failure = new InvalidOperationException("A layout effect sets state every time it runs, which never ends. Check its deps.");
            RenderAndCommit();
            // Layout effects can ask for another render. Effects of this one come before it.
            if (_tree.HasDirtyDescendant) _effects.Flush();
        }
    }

    /// <summary>Resets a form once the state that its action set is on the page, because that can change the defaults.</summary>
    /// <param name="afterTransition">Whether the action was a transition, which has yet to reach the page.</param>
    internal void ResetForm(Fiber form, bool afterTransition)
    {
        if (afterTransition)
        {
            RequestTransition(form, () => _formsToReset.Add(form));
            return;
        }
        _formsToReset.Add(form);
        RequestFlush();
    }

    private void ResetForms()
    {
        foreach (var form in _formsToReset.Where(form => !form.IsRemoved)) _committer.ResetForm(form);
        _formsToReset.Clear();
        SendOperations();
    }

    private void RenderAndCommit()
    {
        _transition.Discard();
        var all = _renderAll;
        _renderAll = false;
        try
        {
            if (_failure is null)
            {
                _renderer.Start(all);
                _renderer.Run();
            }
        }
        catch (Exception error) { _failure = error; }
        Commit();
    }

    /// <summary>Also when the code is there already: that's luck, and it always is in development when publishing splits the app.</summary>
    internal void WarnAboutMissingSuspense()
    {
        if (DevelopmentWarnings.AreOn && !_hasWarnedAboutSuspense) Warn("A [Lazy] component rendered without a <Suspense> above it, so nothing changes on the page until its code has loaded.");
        _hasWarnedAboutSuspense = true;
    }

    private void Commit()
    {
        var failure = _failure;
        if (failure is not null) Clear();
        // Without a fallback to show, the page stays as it was until the code is there.
        if (Suspense.IsWaiting) return;

        _committer.Commit(_tree);
        // What a transition waited for may be gone now.
        _transition.Retry();
        if (failure is not null) ReportUnhandled(failure);
        var callbacks = _afterCommit.ToArray();
        _afterCommit.Clear();
        foreach (var callback in callbacks) callback();
    }

    /// <summary>What React does too when nothing catches an error: an empty page rather than a wrong one.</summary>
    private void Clear()
    {
        _failure = null;
        ChildReconciler.RemoveAll(_tree);
        _tree.Pending = _tree.Rendered = Array.Empty<Node?>();
        _tree.IsDirty = _tree.HasDirtyDescendant = false;
    }

    /// <summary>
    /// Sends an exception to the nearest boundary. An error in a fallback goes on to the next one, but not an error from
    /// cleaning up the content that the fallback replaced.
    /// </summary>
    internal void CaptureError(Fiber fiber, Exception error)
    {
        _transition.Discard();
        for (var parent = fiber.Parent; parent is not null; parent = parent.Parent)
        {
            if (parent is not { Kind: FiberKind.ErrorBoundary, IsRemoved: false, Boundary: { } state }) continue;
            if (state.ShowsFallback && !fiber.IsRemoved) continue;
            state.Error ??= error;
            NotifyBoundary(parent, error);
            parent.MarkDirty();
            RequestFlush();
            return;
        }
        _failure ??= error;
        RequestFlush();
    }

    /// <summary>Calls the boundary's onError, once the commit is done.</summary>
    internal void NotifyBoundary(Fiber boundary, Exception error) => (Journal.Current is null ? _afterCommit : _transition.AfterCommit).Add(() =>
    {
        if (((ErrorBoundary)boundary.Pending!).OnError is not { } onError)
        {
            Warn($"An ErrorBoundary without onError caught an exception. {error}");
            return;
        }
        try { onError(error); }
        catch (Exception second) { ReportUnhandled(second); }
    });

    internal void ReportUnhandled(Exception error)
    {
        _host.ReportError(error);
        UnhandledError?.Invoke(error);
    }

    internal void SendOperations()
    {
        if (!_buffer.IsEmpty) _host.Commit(_buffer.Take());
    }

    internal static string NewId() => $"fibra-{Interlocked.Increment(ref _lastId)}";
    internal void Warn(string message) => _host.Warn(message);
    internal IJsObject GetNode(int id) => _host.GetNode(id);
    internal void RegisterContainer(int id, DomElement element) => _host.RegisterContainer(id, element.Handle);
}
