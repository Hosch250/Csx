namespace Csx;

internal enum FiberKind { Root, Component, Host, Text, Fragment, Context, ErrorBoundary, Suspense, SuspenseContent, Portal, Lazy }

/// <summary>
/// One place in the rendered tree. Unlike React's, a fiber is changed in place, because rendering is synchronous. What
/// still has to reach the DOM is kept in flags until the commit, so a commit can also be held back (Suspense).
/// </summary>
internal sealed class Fiber(Root root, FiberKind kind, object? type, object? key, Fiber? parent) : IComponentInstance
{
    public Root Root { get; } = root;
    public FiberKind Kind { get; } = kind;
    /// <summary>What must stay the same for the fiber to be kept: the tag, the component type and so on.</summary>
    public object? Type { get; } = type;
    public object? Key { get; } = key;

    public Fiber? Parent { get; } = parent;
    public Fiber? Child { get; set; }
    public Fiber? Sibling { get; set; }
    /// <summary>The position in the parent's list, counting children that render nothing.</summary>
    public int Index { get; set; }

    /// <summary>What to render: an Element, a list of nodes or a string.</summary>
    public object? Pending { get; set; }
    /// <summary>What was rendered last.</summary>
    public object? Rendered { get; set; }

    // Set by updates, cleared by rendering.
    public bool IsDirty { get; set; }
    public bool HasDirtyDescendant { get; set; }

    // Set by rendering, cleared by the commit.
    public bool NeedsPlacement { get; set; }
    public bool NeedsUpdate { get; set; }
    public bool HasWorkBelow { get; set; }
    /// <summary>Mounted children that are no longer rendered.</summary>
    public List<Fiber>? Deletions { get; set; }
    public bool HasWork => NeedsPlacement || NeedsUpdate || HasWorkBelow || Deletions is not null;

    /// <summary>Whether a commit has put it on the page.</summary>
    public bool IsMounted { get; set; }
    /// <summary>Whether it's gone from the tree for good. Its state setters then do nothing.</summary>
    public bool IsRemoved { get; set; }

    // Components.
    public List<object>? Cells { get; set; }
    public HashSet<Type>? ContextsRead { get; set; }

    // Elements, text and portals.
    /// <summary>The DOM node, or a portal's target. 0 until mounted.</summary>
    public int NodeId { get; set; }
    public bool IsSvg { get; set; }
    public string Tag => (string)Type!;
    /// <summary>The props that the DOM node has now.</summary>
    public Html.ElementProps? CommittedProps { get; set; }
    /// <summary>Whether its ref must be set once the commit's DOM operations are done.</summary>
    public bool NeedsRef { get; set; }

    public BoundaryState? Boundary { get; set; }
    public SuspenseState? Suspense { get; set; }
    /// <summary>A lazy component's code.</summary>
    public Task? Loading { get; set; }

    public IEnumerable<EffectCell> Effects => Cells?.OfType<EffectCell>() ?? [];

    public void RequestUpdate() => Root.RequestUpdate(this);
    public void ReportError(Exception error) => Root.CaptureError(this, error);

    /// <summary>Flags the ancestors, so that rendering finds this fiber.</summary>
    public void MarkDirty()
    {
        IsDirty = true;
        for (var fiber = Parent; fiber is { HasDirtyDescendant: false }; fiber = fiber.Parent) fiber.HasDirtyDescendant = true;
    }

    public void MarkRemoved()
    {
        IsRemoved = true;
        for (var child = Child; child is not null; child = child.Sibling) child.MarkRemoved();
    }
}

/// <summary>An ErrorBoundary's state.</summary>
internal sealed class BoundaryState
{
    public Exception? Error { get; set; }
    public bool ShowsFallback { get; set; }
}

/// <summary>The state of a Suspense or, for lazy components outside any, of the root.</summary>
internal sealed class SuspenseState
{
    private readonly HashSet<Fiber> _waiting = [];

    /// <summary>Whether a lazy component below still loads. The content is then rendered but not committed.</summary>
    public bool IsWaiting
    {
        get
        {
            _waiting.RemoveWhere(fiber => fiber.IsRemoved);
            return _waiting.Count > 0;
        }
    }

    /// <summary>Whether content that was already on the page is hidden behind the fallback.</summary>
    public bool IsHidden { get; set; }

    public void Wait(Fiber lazy) => _waiting.Add(lazy);
    public void Continue(Fiber lazy) => _waiting.Remove(lazy);
}
