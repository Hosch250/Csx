using Fibra.Browser;

namespace Fibra.Testing.Pages;

/// <summary>A browser event.</summary>
internal sealed class PageEvent(string type) : PageObject("event")
{
    public string Type { get; } = type;
    public bool Bubbles { get; init; } = true;
    public IJsObject? Target { get; set; }
    public bool IsDefaultPrevented { get; private set; }
    public bool IsStopped { get; private set; }

    public override object? Get(string property) => property switch
    {
        "type" => Type,
        "target" => Target,
        "defaultPrevented" => IsDefaultPrevented,
        _ => base.Get(property),
    };

    protected override object? Invoke(string method, object?[] arguments)
    {
        if (method == "preventDefault") IsDefaultPrevented = true;
        else if (method is "stopPropagation" or "stopImmediatePropagation") IsStopped = true;
        else return base.Invoke(method, arguments);
        return null;
    }
}

/// <summary>Brings events to the renderer, as wwwroot/events.js in Fibra.Dom does, and to listeners that components added themselves.</summary>
internal sealed class PageEvents(Page page)
{
    private sealed class Listener(IJsObject target, string type, Action<IJsObject> run, ListenOptions options)
    {
        public ListenOptions Options => options;
        public void Run(PageEvent e) => run(e);
        public bool Wants(IJsObject at, PageEvent e, bool isCapturing) => target == at && type == e.Type && options.Capture == isCapturing;
    }

    private readonly List<Listener> _listeners = [];

    public Action Listen(IJsObject target, string type, Action<IJsObject> listener, ListenOptions options)
    {
        var entry = new Listener(target, type, listener, options);
        _listeners.Add(entry);
        return () => _listeners.Remove(entry);
    }

    /// <summary>Returns false when a handler prevented what the browser does next.</summary>
    public bool Fire(PageNode target, PageEvent e)
    {
        e.Target = target;
        if (!Capture(target, e)) return !e.IsDefaultPrevented;
        var hasReachedRoot = false;
        foreach (var node in target.Path.ToList())
        {
            if (e.Bubbles || node == target) Notify(node, e);
            // The renderer listens here, also for events that don't bubble.
            if (!hasReachedRoot && page.Host.Containers.Contains(node) && !e.IsStopped)
            {
                hasReachedRoot = true;
                DispatchToRoot(target, e);
            }
            if (e.IsStopped) return !e.IsDefaultPrevented;
        }
        if (e.Bubbles)
        {
            Notify(page.Document, e);
            Notify(page.Window, e);
        }
        return !e.IsDefaultPrevented;
    }

    /// <summary>The way down, from the window to the target. Returns false when a listener stopped the event.</summary>
    private bool Capture(PageNode target, PageEvent e)
    {
        foreach (var at in target.Path.Append<IJsObject>(page.Document).Append(page.Window).Reverse())
        {
            Notify(at, e, isCapturing: true);
            if (e.IsStopped) return false;
        }
        return true;
    }

    public void FireOnWindow(PageEvent e)
    {
        e.Target = page.Window;
        Notify(page.Window, e, isCapturing: true);
        Notify(page.Window, e);
    }

    private void Notify(IJsObject target, PageEvent e, bool isCapturing = false)
    {
        foreach (var listener in _listeners.Where(l => l.Wants(target, e, isCapturing)).ToList())
        {
            if (listener.Options.Once) _listeners.Remove(listener);
            listener.Run(e);
        }
    }

    private void DispatchToRoot(PageNode target, PageEvent e)
    {
        Dispatch(target, e.Type, e, isWanted: e.Type != "change" || !target.IsTextBox);
        // React's onChange comes with every keystroke.
        if (e.Type == "input") Dispatch(target, "change", e, isWanted: target.IsTextBox);
        if (e.Type is "mouseout" or "mouseover" or "pointerout" or "pointerover") DispatchEnterLeave(target, e);
    }

    private void Dispatch(PageNode target, string type, PageEvent e, bool isWanted)
    {
        if (isWanted && page.Host.Handles(type) && page.Host.ClosestId(target) is not 0 and var id) page.Host.Root.Dispatch(id, type, e);
    }

    private void DispatchEnterLeave(PageNode target, PageEvent e)
    {
        var kind = e.Type.StartsWith("mouse", StringComparison.Ordinal) ? "mouse" : "pointer";
        var (id, related) = (page.Host.ClosestId(target), page.Host.ClosestId(e.Get("relatedTarget") as PageNode));
        var (from, to) = e.Type.EndsWith("out", StringComparison.Ordinal) ? (id, related) : (0, id);
        // Coming from another element of the root, "out" has already told it.
        if (from != to && (from != 0 || related == 0)) page.Host.Root.DispatchEnterLeave(kind, from, to, e);
    }
}
