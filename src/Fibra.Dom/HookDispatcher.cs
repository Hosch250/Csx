namespace Fibra;

/// <summary>Runs components, and gives their hooks the cells of the component that is rendering.</summary>
internal sealed class HookDispatcher(Root root) : IDispatcher
{
    private const int MaxRepeats = 25;

    private Fiber? _component;
    private int _index;

    public Node? Render(Fiber fiber, ComponentElement element)
    {
        var (outer, outerIndex, previous) = (_component, _index, Dispatcher.Current);
        (_component, Dispatcher.Current) = (fiber, this);
        try
        {
            // A component may set its own state while it renders. It then renders again at once.
            for (var i = 0; i < MaxRepeats; i++)
            {
                var result = RenderOnce(fiber, element);
                if (!fiber.IsDirty) return result;
            }
            throw new InvalidOperationException($"{element.ComponentType.Name} sets its state on every render, which never ends.");
        }
        finally { (_component, _index, Dispatcher.Current) = (outer, outerIndex, previous); }
    }

    private Node? RenderOnce(Fiber fiber, ComponentElement element)
    {
        fiber.IsDirty = false;
        fiber.ContextsRead = null;
        _index = 0;
        var result = element.Render();
        fiber.Cells ??= [];
        if (_index != fiber.Cells.Count) throw ChangedHooks(element.ComponentType);
        return result;
    }

    public bool IsRendering(Fiber fiber) => _component == fiber;

    T IDispatcher.UseCell<T>(Func<IComponentInstance, T> create)
    {
        var component = _component!;
        var cells = component.Cells ??= [];
        // Before its first render ends, a component has nothing in Rendered.
        if (_index == cells.Count && component.Rendered is null) cells.Add(create(component));
        if (_index >= cells.Count || cells[_index++] is not T cell) throw ChangedHooks((Type)component.Type!);
        return cell;
    }

    private static InvalidOperationException ChangedHooks(Type component) =>
        new($"{component.Name} called other hooks than on its previous render. Hooks must be called in the same order on every render.");

    T IDispatcher.ReadContext<T>(Type context, Func<T> defaultValue)
    {
        (_component!.ContextsRead ??= []).Add(context);
        for (var fiber = _component.Parent; fiber is not null; fiber = fiber.Parent)
        {
            // Forms provide their state without an element for it.
            if (context == typeof(FormState) && fiber is { Kind: FiberKind.Host, Tag: "form" }) return (T)(object)(fiber.Form ??= new());
            if (fiber.Kind == FiberKind.Context && (Type)fiber.Type! == context) return ((ContextElement<T>)fiber.Pending!).Value;
        }
        return defaultValue();
    }

    string IDispatcher.NewId() => root.NewId();
}
