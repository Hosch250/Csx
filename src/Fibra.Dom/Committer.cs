namespace Fibra;

/// <summary>
/// The commit phase: turns the flags that rendering left into DOM operations, then sets refs and runs layout effects.
/// </summary>
internal sealed class Committer
{
    private readonly Root _root;
    private readonly DomBuffer _buffer;
    private readonly PropsWriter _props;
    private readonly EffectQueue _effects;

    private readonly HashSet<string> _eventTypes = [];
    private readonly List<int> _containers = [DomBuffer.Container];
    private readonly List<int> _focus = [];
    /// <summary>Children waiting for <see cref="Mutate"/>, for all levels in one list.</summary>
    private readonly List<Fiber> _stack = [];
    private int _lastNode = DomBuffer.Container;

    public Committer(Root root, DomBuffer buffer, EffectQueue effects)
    {
        (_root, _buffer, _effects) = (root, buffer, effects);
        _props = new(buffer, Listen, root.Warn);
    }

    /// <summary>The mounted elements by DOM node id.</summary>
    public Dictionary<int, Fiber> Elements { get; } = [];

    public void Commit(Fiber tree)
    {
        if (tree.HasWork) Mutate(tree, DomBuffer.Container);
        foreach (var node in _focus) _buffer.Focus(node);
        _focus.Clear();
        _root.SendOperations();
        if (tree.HasWork) FinishLayout(tree);
    }

    /// <summary>A controlled input keeps showing its value when the handler didn't accept the change.</summary>
    public void RestoreControls(Fiber target)
    {
        RestoreControl(target);
        // Checking a radio button unchecks the others.
        var attributes = target.CommittedProps?.Attributes;
        if (attributes?.GetValueOrDefault("type") != "radio" || attributes.GetValueOrDefault("name") is not { } name) return;
        foreach (var other in Elements.Values)
            if (other != target && other.Tag == "input" && other.CommittedProps?.Attributes.GetValueOrDefault("name") == name)
                RestoreControl(other);
    }

    /// <summary>Clears a form after its action. What components control keeps showing their state.</summary>
    public void ResetForm(Fiber form)
    {
        _buffer.ResetForm(form.NodeId);
        // All of them, because a field can be outside the form and name it in its "form" attribute.
        foreach (var element in Elements.Values) RestoreControl(element);
    }

    private void RestoreControl(Fiber fiber)
    {
        if (fiber.CommittedProps?.Control is { IsControlled: true } control) _props.RestoreControl(fiber.NodeId, control);
    }

    /// <summary>
    /// For a fiber that has work. Goes through siblings from last to first. So whatever a node must be inserted before is
    /// already in its place.
    /// </summary>
    private void Mutate(Fiber fiber, int container)
    {
        if (fiber.HasDeletions)
        {
            foreach (var deleted in fiber.Deletions) Unmount(deleted, removeNodes: true);
            fiber.ClearDeletions();
        }

        switch (fiber.Kind)
        {
            case FiberKind.Host: MutateElement(fiber); break;
            case FiberKind.Text: MutateText(fiber); break;
            case FiberKind.Portal: MutatePortal(fiber); break;
            case FiberKind.Suspense: MutateSuspense(fiber, container); break;
            default:
                if (fiber.NeedsUpdate && fiber.HasPendingEffects) CleanUpLayoutEffects(fiber);
                MutateChildren(fiber, container);
                break;
        }

        // The nodes of a new component have placed themselves.
        var isNode = fiber.Kind is FiberKind.Host or FiberKind.Text;
        if (fiber.NeedsPlacement && (isNode || fiber.IsMounted)) Place(fiber, container);
        fiber.NeedsPlacement = false;
        fiber.IsMounted = true;
    }

    private void MutateChildren(Fiber fiber, int container)
    {
        var start = _stack.Count;
        for (var child = fiber.Child; child is not null; child = child.Sibling)
            if (child.HasWork) _stack.Add(child);
        while (_stack.Count > start)
        {
            var child = _stack[^1];
            _stack.RemoveAt(_stack.Count - 1);
            Mutate(child, container);
        }
    }

    private void MutateElement(Fiber fiber)
    {
        var props = ((IntrinsicElement)fiber.Pending!).Props as Html.ElementProps;
        var old = fiber.CommittedProps;
        var isNew = !fiber.IsMounted;
        if (isNew)
        {
            fiber.NodeId = ++_lastNode;
            fiber.IsSvg = IsSvg(fiber);
            Elements[fiber.NodeId] = fiber;
            _buffer.CreateElement(fiber.NodeId, fiber.Tag, fiber.IsSvg);
            if (props?.HasAutoFocus == true) _focus.Add(fiber.NodeId);
        }

        _props.Write(fiber.NodeId, old, props);
        MutateChildren(fiber, fiber.NodeId);
        // A select also needs this when only its options changed.
        if (props is not null && (fiber.NeedsUpdate || fiber.Tag == "select")) _props.WriteControl(fiber.NodeId, props.Control, isNew ? null : old?.Control ?? ControlState.None);

        if (!Equals(old?.RefValue?.Target, props?.RefValue?.Target))
        {
            DetachRef(fiber);
            fiber.NeedsRef = true;
        }
        fiber.CommittedProps = props;
    }

    private static bool IsSvg(Fiber fiber)
    {
        if (fiber.Tag == "svg") return true;
        var parent = fiber.Parent;
        while (parent is { Kind: not (FiberKind.Host or FiberKind.Portal) }) parent = parent.Parent;
        return parent is { Kind: FiberKind.Host, IsSvg: true, Tag: not "foreignObject" };
    }

    private void MutateText(Fiber fiber)
    {
        var text = (string)fiber.Pending!;
        if (fiber.IsMounted)
        {
            if (fiber.NeedsUpdate) _buffer.SetText(fiber.NodeId, text);
            return;
        }
        fiber.NodeId = ++_lastNode;
        _buffer.CreateText(fiber.NodeId, text);
    }

    private void MutatePortal(Fiber fiber)
    {
        if (!fiber.IsMounted)
        {
            fiber.NodeId = ++_lastNode;
            _root.RegisterContainer(fiber.NodeId, ((Portal)fiber.Pending!).Target);
            _containers.Add(fiber.NodeId);
            foreach (var type in _eventTypes) _buffer.Listen(fiber.NodeId, type);
        }
        MutateChildren(fiber, fiber.NodeId);
    }

    /// <summary>
    /// While its content waits for code, the content isn't committed: its flags stay for later, its effects don't run,
    /// and what was already on the page is hidden.
    /// </summary>
    private void MutateSuspense(Fiber fiber, int container)
    {
        var state = fiber.Suspense!;
        var content = fiber.Child!;
        if (content.Sibling is { HasWork: true } fallback) Mutate(fallback, container);

        if (!state.IsWaiting && content.HasWork) Mutate(content, container);
        if (state.IsHidden == state.IsWaiting || !content.IsMounted) return;
        state.IsHidden = state.IsWaiting;
        // What the new content no longer has is still on the page too, until the commit that shows it.
        foreach (var node in TopNodes(content, forSuspense: true))
        {
            if (state.IsHidden) _buffer.Hide(node);
            else _buffer.Show(node);
        }
    }

    private void Listen(string eventType)
    {
        if (!_eventTypes.Add(eventType)) return;
        foreach (var container in _containers) _buffer.Listen(container, eventType);
    }

    private void Place(Fiber fiber, int container)
    {
        var before = FindNext(fiber);
        foreach (var node in TopNodes(fiber).AsEnumerable().Reverse())
        {
            _buffer.Insert(container, node, before);
            before = node;
        }
    }

    /// <summary>The DOM node that comes after the fiber in the same container.</summary>
    private static int FindNext(Fiber fiber)
    {
        while (true)
        {
            while (fiber.Sibling is null)
            {
                if (fiber.Parent is null or { Kind: FiberKind.Host or FiberKind.Portal or FiberKind.Root }) return DomBuffer.AtEnd;
                fiber = fiber.Parent;
            }
            fiber = fiber.Sibling;
            if (FirstNode(fiber) is not DomBuffer.AtEnd and var node) return node;
        }
    }

    private static int FirstNode(Fiber fiber)
    {
        // Content that Suspense holds back can still have placements to do.
        if (!fiber.IsMounted || fiber.NeedsPlacement || fiber.Kind == FiberKind.Portal) return DomBuffer.AtEnd;
        if (fiber.Kind is FiberKind.Host or FiberKind.Text) return fiber.NodeId;
        for (var child = fiber.Child; child is not null; child = child.Sibling)
            if (FirstNode(child) is not DomBuffer.AtEnd and var node) return node;
        return DomBuffer.AtEnd;
    }

    /// <summary>The outermost DOM nodes that the fiber has on the page.</summary>
    /// <param name="forSuspense">Also those in portals, and those that the next commit removes.</param>
    private static List<int> TopNodes(Fiber fiber, bool forSuspense = false)
    {
        List<int> nodes = [];
        AddTopNodes(fiber, forSuspense, nodes);
        return nodes;
    }

    private static void AddTopNodes(Fiber fiber, bool forSuspense, List<int> nodes)
    {
        if (fiber.Kind is FiberKind.Host or FiberKind.Text)
        {
            if (fiber.NodeId != 0) nodes.Add(fiber.NodeId);
            return;
        }
        if (fiber.Kind == FiberKind.Portal && !forSuspense) return;
        for (var child = fiber.Child; child is not null; child = child.Sibling) AddTopNodes(child, forSuspense, nodes);
        if (!forSuspense) return;
        foreach (var deleted in fiber.Deletions) AddTopNodes(deleted, forSuspense, nodes);
    }

    /// <summary>Cleans up a removed subtree: effects, refs and DOM nodes.</summary>
    /// <param name="removeNodes">False inside an element that is removed itself.</param>
    private void Unmount(Fiber fiber, bool removeNodes)
    {
        if (!fiber.IsMounted) return;
        foreach (var effect in fiber.Effects)
        {
            if (effect.IsLayout) _effects.Guard(fiber, effect.CleanUp);
            else _effects.AddCleanup(fiber, effect);
        }
        DetachRef(fiber);
        if (fiber.Kind is FiberKind.Host or FiberKind.Text && removeNodes) _buffer.Remove(fiber.NodeId);
        if (fiber.NodeId != 0) _buffer.Forget(fiber.NodeId);
        Elements.Remove(fiber.NodeId);
        if (fiber.Kind == FiberKind.Portal) _containers.Remove(fiber.NodeId);

        removeNodes = fiber.Kind != FiberKind.Host && (removeNodes || fiber.Kind == FiberKind.Portal);
        for (var child = fiber.Child; child is not null; child = child.Sibling) Unmount(child, removeNodes);
        // Removed earlier, in content that Suspense held back.
        foreach (var deleted in fiber.Deletions) Unmount(deleted, removeNodes);
    }

    private void DetachRef(Fiber fiber)
    {
        if (fiber.DetachRef is not { } detach) return;
        fiber.DetachRef = null;
        _effects.Guard(fiber, detach);
    }

    private void CleanUpLayoutEffects(Fiber fiber)
    {
        foreach (var effect in fiber.Effects)
            if (effect is { IsLayout: true, IsPending: true }) _effects.Guard(fiber, effect.CleanUp);
    }

    /// <summary>For a fiber that has work. Children first: sets refs, runs layout effects, queues the other effects, and clears the flags.</summary>
    private void FinishLayout(Fiber fiber)
    {
        for (var child = fiber.Child; child is not null; child = child.Sibling)
            if (child.HasWork && (child.Kind != FiberKind.SuspenseContent || !fiber.Suspense!.IsWaiting)) FinishLayout(child);

        if (fiber.NeedsRef && fiber.CommittedProps?.RefValue is { } reference)
            _effects.Guard(fiber, () => fiber.DetachRef = reference.Attach(_root.GetNode(fiber.NodeId)));
        fiber.NeedsRef = false;
        foreach (var effect in fiber.NeedsUpdate && fiber.HasPendingEffects ? fiber.Effects : [])
        {
            if (!effect.IsPending) continue;
            if (effect.IsLayout) _effects.Guard(fiber, effect.Run);
            else _effects.Add(fiber, effect);
        }
        fiber.NeedsUpdate = fiber.HasWorkBelow = false;
    }
}
