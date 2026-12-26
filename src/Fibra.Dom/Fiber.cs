namespace Fibra;

internal enum FiberKind { Root, Component, Host, Text, Fragment, Context, ErrorBoundary, Suspense, SuspenseContent, Portal, Lazy }

/// <summary>What rendering changes in a fiber, and a transition may have to take back.</summary>
internal struct FiberState
{
    public Fiber? Child, Sibling;
    public int Index;
    public object? Pending, Rendered;
    public bool IsDirty, HasDirtyDescendant, NeedsPlacement, NeedsUpdate, HasWorkBelow, IsRemoved;
    public Deletion? Deletions;
    public List<object>? Cells;
    public HashSet<Type>? ContextsRead;
}

/// <summary>A mounted child that is no longer rendered, and those before it.</summary>
internal sealed record Deletion(Fiber Fiber, Deletion? Previous);

/// <summary>
/// One place in the rendered tree. Unlike React's, a fiber is changed in place. A transition keeps the old state in its
/// <see cref="Journal"/>. What still has to reach the DOM is kept in flags until the commit, so a commit can also be
/// held back (Suspense).
/// </summary>
internal sealed class Fiber : Journaled<FiberState>, IComponentInstance, IDiscardable
{
    public Fiber(Root root, FiberKind kind, object? type, object? key, Fiber? parent) : base(default)
    {
        (Root, Kind, Type, Key, Parent) = (root, kind, type, key, parent);
        Journal.Current?.AddCreated(this);
    }

    public Root Root { get; }
    public FiberKind Kind { get; }
    /// <summary>What must stay the same for the fiber to be kept: the tag, the component type and so on.</summary>
    public object? Type { get; }
    public object? Key { get; }

    public Fiber? Parent { get; }

    // The setters look first, because Edit costs more than reading, and most of the time nothing changes.
    public Fiber? Child { get => State.Child; set { if (!ReferenceEquals(State.Child, value)) Edit().Child = value; } }
    public Fiber? Sibling { get => State.Sibling; set { if (!ReferenceEquals(State.Sibling, value)) Edit().Sibling = value; } }
    /// <summary>The position in the parent's list, counting children that render nothing.</summary>
    public int Index { get => State.Index; set { if (State.Index != value) Edit().Index = value; } }

    /// <summary>What to render: an Element, a list of nodes or a string.</summary>
    public object? Pending { get => State.Pending; set { if (!ReferenceEquals(State.Pending, value)) Edit().Pending = value; } }
    /// <summary>What was rendered last.</summary>
    public object? Rendered { get => State.Rendered; set { if (!ReferenceEquals(State.Rendered, value)) Edit().Rendered = value; } }

    // Set by updates, cleared by rendering.
    public bool IsDirty { get => State.IsDirty; set { if (State.IsDirty != value) Edit().IsDirty = value; } }
    public bool HasDirtyDescendant { get => State.HasDirtyDescendant; set { if (State.HasDirtyDescendant != value) Edit().HasDirtyDescendant = value; } }

    // Set by rendering, cleared by the commit.
    public bool NeedsPlacement { get => State.NeedsPlacement; set { if (State.NeedsPlacement != value) Edit().NeedsPlacement = value; } }
    public bool NeedsUpdate { get => State.NeedsUpdate; set { if (State.NeedsUpdate != value) Edit().NeedsUpdate = value; } }
    public bool HasWorkBelow { get => State.HasWorkBelow; set { if (State.HasWorkBelow != value) Edit().HasWorkBelow = value; } }
    /// <summary>Mounted children that are no longer rendered.</summary>
    public IEnumerable<Fiber> Deletions
    {
        get
        {
            var fibers = new List<Fiber>();
            for (var deletion = State.Deletions; deletion is not null; deletion = deletion.Previous) fibers.Add(deletion.Fiber);
            fibers.Reverse();
            return fibers;
        }
    }
    public bool HasDeletions => State.Deletions is not null;
    /// <summary>Whether the commit has something to do here or below. Reads the state once, because all siblings of a change are asked.</summary>
    public bool HasWork
    {
        get
        {
            ref readonly var state = ref State;
            return state.NeedsPlacement || state.NeedsUpdate || state.HasWorkBelow || state.Deletions is not null;
        }
    }
    /// <summary>Whether rendering has something to do here or below. Reads the state once too.</summary>
    public bool NeedsRender
    {
        get
        {
            ref readonly var state = ref State;
            return state.IsDirty || state.HasDirtyDescendant || !ReferenceEquals(state.Pending, state.Rendered);
        }
    }

    /// <summary>Whether a commit has put it on the page.</summary>
    public bool IsMounted { get; set; }
    /// <summary>Whether it's gone from the tree for good. Its state setters then do nothing.</summary>
    public bool IsRemoved { get => State.IsRemoved; private set => Edit().IsRemoved = value; }

    // Components.
    public List<object>? Cells { get => State.Cells; set => Edit().Cells = value; }
    public HashSet<Type>? ContextsRead { get => State.ContextsRead; set { if (!ReferenceEquals(State.ContextsRead, value)) Edit().ContextsRead = value; } }

    // Elements, text and portals.
    /// <summary>The DOM node, or a portal's target. 0 until mounted.</summary>
    public int NodeId { get; set; }
    public bool IsSvg { get; set; }
    public string Tag => (string)Type!;
    /// <summary>The props that the DOM node has now.</summary>
    public Html.ElementProps? CommittedProps { get; set; }
    /// <summary>Whether its ref must be set once the commit's DOM operations are done.</summary>
    public bool NeedsRef { get; set; }
    /// <summary>Tells the ref that the element is gone. Null when nothing has to.</summary>
    public Action? DetachRef { get; set; }

    /// <summary>What UseFormStatus reads. Only for forms, once it's needed.</summary>
    public FormState? Form { get; set; }
    public BoundaryState? Boundary { get; set; }
    public SuspenseState? Suspense { get; set; }
    /// <summary>A lazy component's code.</summary>
    public Task? Loading { get; set; }

    public IEnumerable<EffectCell> Effects => Cells?.OfType<EffectCell>() ?? [];
    /// <summary>A loop and not LINQ, because this runs for every component that renders.</summary>
    public bool HasPendingEffects
    {
        get
        {
            if (Cells is not { } cells) return false;
            foreach (var cell in cells)
                if (cell is EffectCell { IsPending: true }) return true;
            return false;
        }
    }

    public bool BeginUpdate() => Root.BeginUpdate();
    public void RequestUpdate() => Root.RequestUpdate(this);
    public void RequestTransition(Action? finish) => Root.RequestTransition(this, finish);
    public void ReportError(Exception error) => Root.CaptureError(this, error);
    public void ReportUnhandled(Exception error) => Root.ReportUnhandled(error);

    /// <summary>Flags the ancestors, so that rendering finds this fiber.</summary>
    public void MarkDirty()
    {
        IsDirty = true;
        for (var fiber = Parent; fiber is { HasDirtyDescendant: false }; fiber = fiber.Parent) fiber.HasDirtyDescendant = true;
    }

    public void AddDeletion(Fiber child) => Edit().Deletions = new(child, State.Deletions);
    public void ClearDeletions()
    {
        if (HasDeletions) Edit().Deletions = null;
    }

    public void MarkRemoved()
    {
        IsRemoved = true;
        for (var child = Child; child is not null; child = child.Sibling) child.MarkRemoved();
    }

    void IDiscardable.Discard() => IsRemoved = true;
}

/// <summary>An ErrorBoundary's state.</summary>
internal sealed class BoundaryState() : Journaled<(Exception? Error, bool ShowsFallback)>(default)
{
    public Exception? Error { get => State.Error; set => Edit().Error = value; }
    public bool ShowsFallback { get => State.ShowsFallback; set => Edit().ShowsFallback = value; }
}

/// <summary>The state of a Suspense or, for lazy components outside any, of the root.</summary>
internal sealed class SuspenseState() : Journaled<(Fiber[]? Waiting, bool _)>(default)
{
    private Fiber[] Waiting => State.Waiting ?? [];

    /// <summary>Whether a lazy component below still loads. The content is then rendered but not committed.</summary>
    public bool IsWaiting => Waiting.Any(fiber => !fiber.IsRemoved);

    /// <summary>Whether content that was already on the page is hidden behind the fallback.</summary>
    public bool IsHidden { get; set; }

    public void Wait(Fiber lazy)
    {
        if (!Waiting.Contains(lazy)) Edit().Waiting = [.. Waiting.Where(fiber => !fiber.IsRemoved), lazy];
    }

    public void Continue(Fiber lazy)
    {
        if (Waiting.Contains(lazy)) Edit().Waiting = [.. Waiting.Where(fiber => fiber != lazy)];
    }
}
