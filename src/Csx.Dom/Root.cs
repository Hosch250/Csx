using Csx.Browser;

namespace Csx;

/// <summary>A tree of components in one place on the page: schedules rendering, commits and effects (spec 7.1).</summary>
public sealed class Root
{
    private const int MaxNestedUpdates = 50;

    private readonly IDomHost _host;
    private readonly DomBuffer _buffer = new();
    private readonly EffectQueue _effects;
    private readonly TreeRenderer _renderer;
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
        _renderer = new(this);
        _committer = new(this, _buffer, _effects);
        _events = new(this);
        _forms = new(this);
        MissingKeys = new(this);
        _tree = new(this, FiberKind.Root, null, null, null) { Pending = Array.Empty<Node?>() };
        Culture.Changed += OnCultureChanged;
    }

    /// <summary>Raised for exceptions in event handlers, and for others that no ErrorBoundary caught.</summary>
    public event Action<Exception>? UnhandledError;

    /// <summary>For lazy components outside every Suspense.</summary>
    internal SuspenseState Suspense { get; } = new();
    internal MissingKeyWarnings MissingKeys { get; }

    public void Render(Node? tree)
    {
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
        _renderAll = _tree.IsDirty = true;
        RequestFlush();
    }

    internal void RequestUpdate(Fiber fiber)
    {
        if (fiber.IsRemoved) return;
        if (_renderer.IsRendering(fiber))
        {
            fiber.IsDirty = true; // HookDispatcher renders it again right away
            return;
        }
        fiber.MarkDirty();
        RequestFlush();
    }

    private void RequestFlush()
    {
        if (_isFlushing || _isBatching || _isFlushScheduled) return;
        _isFlushScheduled = true;
        _host.ScheduleFlush();
    }

    /// <summary>Runs the waiting effects, and renders what changed.</summary>
    internal void Flush()
    {
        if (_isFlushing) return;
        _isFlushScheduled = false;
        _isFlushing = true;
        Culture.Apply();
        try
        {
            _effects.Flush();
            for (var i = 0; _tree.IsDirty || _tree.HasDirtyDescendant || _failure is not null; i++)
            {
                if (i == MaxNestedUpdates)
                    _failure = new InvalidOperationException("A layout effect sets state every time it runs, which never ends. Check its deps.");
                RenderAndCommit();
                // Layout effects can ask for another render. Effects of this one come before it.
                if (_tree.HasDirtyDescendant) _effects.Flush();
            }
            ResetForms();
        }
        finally { _isFlushing = false; }
        if (!_effects.IsEmpty) _host.ScheduleEffects();
    }

    /// <summary>Resets a form once the state that its action set is on the page, because that can change the defaults.</summary>
    internal void ResetForm(Fiber form)
    {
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
        var all = _renderAll;
        _renderAll = false;
        try
        {
            if (_failure is null) _renderer.Render(_tree, all);
        }
        catch (Exception error) { _failure = error; }

        var failure = _failure;
        if (failure is not null) Clear();
        if (Suspense.IsWaiting)
        {
            // Without a fallback to show, the page stays as it was until the code is there.
            if (DevelopmentWarnings.AreOn && !_hasWarnedAboutSuspense) Warn("A [Lazy] component rendered without a <Suspense> above it, so nothing changes on the page until its code has loaded.");
            _hasWarnedAboutSuspense = true;
            return;
        }

        _committer.Commit(_tree);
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

    /// <summary>Handles an event on an element, then renders at most once.</summary>
    internal void Dispatch(int node, string type, IJsObject native)
    {
        if (!_committer.Elements.TryGetValue(node, out var target)) return;
        Batch(() =>
        {
            _events.Dispatch(target, type, native);
            if (type == "submit") _forms.Submit(target, ButtonOf(native), native);
        });
        if (type != "change" || target.IsRemoved) return;
        _committer.RestoreControls(target);
        SendOperations();
    }

    private Fiber? ButtonOf(IJsObject submit) =>
        submit.Get("submitter") is IJsObject button ? _committer.Elements.GetValueOrDefault(_host.GetId(button)) : null;

    /// <param name="from">The element that the pointer left, or 0 when it came from outside.</param>
    internal void DispatchEnterLeave(string kind, int from, int to, IJsObject native) => Batch(() => _events.DispatchEnterLeave(
        kind, _committer.Elements.GetValueOrDefault(from), _committer.Elements.GetValueOrDefault(to), native));

    private void Batch(Action action)
    {
        Culture.Apply();
        var wasBatching = _isBatching;
        _isBatching = true;
        try { action(); }
        finally { _isBatching = wasBatching; }
        if (!_isBatching) Flush();
    }

    /// <summary>
    /// Sends an exception to the nearest boundary. An error in a fallback goes on to the next one, but not an error from
    /// cleaning up the content that the fallback replaced.
    /// </summary>
    internal void CaptureError(Fiber fiber, Exception error)
    {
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
    internal void NotifyBoundary(Fiber boundary, Exception error) => _afterCommit.Add(() =>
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

    internal string NewId() => $"csx-{Interlocked.Increment(ref _lastId)}";
    internal void Warn(string message) => _host.Warn(message);
    internal IJsObject GetNode(int id) => _host.GetNode(id);
    internal void RegisterContainer(int id, DomElement element) => _host.RegisterContainer(id, element.Handle);
}
