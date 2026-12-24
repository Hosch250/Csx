namespace Csx;

/// <summary>
/// The render phase: runs the components that need it and updates the fibers. It doesn't touch the DOM, and only leaves
/// flags for the <see cref="Committer"/>.
/// </summary>
internal sealed class TreeRenderer(Root root)
{
    private readonly HookDispatcher _hooks = new(root);
    private bool _renderAll;

    /// <param name="all">Renders every fiber, even unchanged ones.</param>
    public void Render(Fiber tree, bool all)
    {
        _renderAll = all;
        Visit(tree);
    }

    public bool IsRendering(Fiber fiber) => _hooks.IsRendering(fiber);

    private void Visit(Fiber fiber)
    {
        var mustRender = _renderAll || fiber.IsDirty;
        var isChanged = mustRender || !ReferenceEquals(fiber.Pending, fiber.Rendered);
        if (!isChanged && !fiber.HasDirtyDescendant) return;
        // Cleared first, because a component below can still ask for another render.
        fiber.IsDirty = fiber.HasDirtyDescendant = false;

        if (fiber.Kind == FiberKind.ErrorBoundary) RenderErrorBoundary(fiber, isChanged);
        else if (fiber.Kind == FiberKind.Suspense) RenderSuspense(fiber);
        else
        {
            if (isChanged) RenderSelf(fiber, mustRender);
            VisitChildren(fiber);
        }
        fiber.Rendered = fiber.Pending;
    }

    private void VisitChildren(Fiber fiber)
    {
        for (var child = fiber.Child; child is not null; child = child.Sibling)
        {
            Visit(child);
            // Content that Suspense held back still has work from earlier renders.
            fiber.HasWorkBelow |= child.HasWork;
        }
    }

    private void RenderSelf(Fiber fiber, bool mustRender)
    {
        switch (fiber.Kind)
        {
            case FiberKind.Component:
                RenderComponent(fiber, (ComponentElement)fiber.Pending!, mustRender);
                break;
            case FiberKind.Host:
                fiber.NeedsUpdate = true;
                var element = (IntrinsicElement)fiber.Pending!;
                var hasOwnHtml = (element.Props as Html.ElementProps)?.InnerHtmlValue is not null;
                ChildReconciler.Reconcile(fiber, hasOwnHtml ? [] : element.Children);
                break;
            case FiberKind.Text:
                fiber.NeedsUpdate |= !Equals(fiber.Pending, fiber.Rendered);
                break;
            case FiberKind.Root or FiberKind.Fragment or FiberKind.SuspenseContent:
                ChildReconciler.Reconcile(fiber, (IReadOnlyList<Node?>)fiber.Pending!);
                break;
            case FiberKind.Context:
                RenderContext(fiber, (ContextElement)fiber.Pending!);
                break;
            case FiberKind.Portal:
                ChildReconciler.Reconcile(fiber, ((Portal)fiber.Pending!).Children.ToArray());
                break;
            case FiberKind.Lazy:
                RenderLazy(fiber, (LazyElement)fiber.Pending!);
                break;
        }
    }

    private void RenderComponent(Fiber fiber, ComponentElement element, bool mustRender)
    {
        if (!mustRender && element.IsMemo && fiber.Rendered is ComponentElement last && element.HasSameProps(last)) return;
        ChildReconciler.Reconcile(fiber, [_hooks.Render(fiber, element)]);
        fiber.NeedsUpdate |= fiber.Effects.Any(effect => effect.IsPending);
    }

    private static void RenderContext(Fiber fiber, ContextElement element)
    {
        if (fiber.Rendered is ContextElement last && !element.HasSameValue(last)) MarkReaders(fiber, element.Context);
        ChildReconciler.Reconcile(fiber, element.Children.ToArray());
    }

    /// <summary>Makes the components that read a context render again, even below [Memo] components.</summary>
    private static bool MarkReaders(Fiber parent, Type context)
    {
        var found = false;
        for (var child = parent.Child; child is not null; child = child.Sibling)
        {
            if (child.ContextsRead?.Contains(context) == true) found = child.IsDirty = true;
            // Below another provider of the same context, that one's value counts.
            if (child.Kind == FiberKind.Context && (Type)child.Type! == context) continue;
            if (!MarkReaders(child, context)) continue;
            found = child.HasDirtyDescendant = true;
        }
        return found;
    }

    private void RenderErrorBoundary(Fiber fiber, bool isChanged)
    {
        var element = (ErrorBoundary)fiber.Pending!;
        var state = fiber.Boundary ??= new();
        if (state.Error is null)
        {
            try
            {
                if (isChanged) RenderBoundaryContent(fiber, state, element.Children.ToArray(), isFallback: false);
                VisitChildren(fiber);
                return;
            }
            catch (Exception error)
            {
                state.Error = error;
                root.NotifyBoundary(fiber, error);
                isChanged = true;
            }
        }

        // Not in the try: an error in the fallback itself goes to the next boundary.
        if (isChanged) RenderBoundaryContent(fiber, state, [element.Fallback(state.Error, () => Reset(fiber, state))], isFallback: true);
        VisitChildren(fiber);
    }

    private static void RenderBoundaryContent(Fiber fiber, BoundaryState state, IReadOnlyList<Node?> content, bool isFallback)
    {
        // Also after a failed render, which can leave the children half updated.
        if (state.ShowsFallback != isFallback) ChildReconciler.RemoveAll(fiber);
        state.ShowsFallback = isFallback;
        ChildReconciler.Reconcile(fiber, content);
    }

    private static void Reset(Fiber fiber, BoundaryState state)
    {
        if (state.Error is null) return;
        state.Error = null;
        fiber.RequestUpdate();
    }

    private void RenderSuspense(Fiber fiber)
    {
        var element = (Suspense)fiber.Pending!;
        var state = fiber.Suspense ??= new();
        var content = fiber.Child ??= new(root, FiberKind.SuspenseContent, null, null, fiber) { NeedsPlacement = true };
        // While waiting, the content still renders in full, so that all of its lazy components start to load.
        if (!ReferenceEquals(element, fiber.Rendered)) content.Pending = element.Children.ToArray();
        Visit(content);

        if (state.IsWaiting)
        {
            var fallback = content.Sibling ??= new(root, FiberKind.Fragment, null, null, fiber) { NeedsPlacement = true, Index = 1 };
            if (fallback.Pending is null || !ReferenceEquals(element, fiber.Rendered)) fallback.Pending = new Node?[] { element.Fallback };
            Visit(fallback);
        }
        else if (content.Sibling is { } fallback)
        {
            ChildReconciler.Remove(fiber, fallback);
            content.Sibling = null;
        }
        // The commit decides what to show from the state, so it always has to look.
        fiber.HasWorkBelow = true;
    }

    private void RenderLazy(Fiber fiber, LazyElement element)
    {
        var suspense = SuspenseOf(fiber);
        var isFirst = fiber.Loading is null;
        var loading = fiber.Loading ??= element.Assembly.LoadAsync();
        if (loading.IsCompleted)
        {
            suspense.Continue(fiber);
            loading.GetAwaiter().GetResult(); // throws when loading failed
            ChildReconciler.Reconcile(fiber, [element.CreateElement()]);
            return;
        }
        suspense.Wait(fiber);
        if (isFirst) UpdateWhenDone(fiber, loading);
    }

    private static async void UpdateWhenDone(Fiber fiber, Task loading)
    {
        try { await loading; }
        catch { /* Rendering the fiber again throws it where a boundary can catch it. */ }
        fiber.RequestUpdate();
    }

    /// <summary>The nearest Suspense that has the fiber in its content, not in its fallback.</summary>
    private SuspenseState SuspenseOf(Fiber fiber)
    {
        for (var parent = fiber.Parent; parent is not null; parent = parent.Parent)
            if (parent.Kind == FiberKind.SuspenseContent) return parent.Parent!.Suspense!;
        return root.Suspense;
    }
}
