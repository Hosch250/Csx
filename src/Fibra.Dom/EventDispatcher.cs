using Fibra.Browser;

namespace Fibra;

/// <summary>
/// Runs the handlers for a browser event. The path follows the component tree, not the DOM: an event inside a Portal
/// reaches the elements around the portal's place in the tree.
/// </summary>
internal sealed class EventDispatcher(Root root)
{
    // These only concern the element itself.
    private static readonly HashSet<string> NotBubbling = ["scroll", "scrollend"];
    private static readonly HashSet<string> DisabledTags = ["button", "input", "select", "textarea"];

    public void Dispatch(Fiber target, string type, IJsObject native)
    {
        var path = PathFrom(target);
        var run = new Run(root, type, native);
        foreach (var element in Enumerable.Reverse(path)) run.Invoke(element, capture: true);
        foreach (var element in NotBubbling.Contains(type) ? [target] : path) run.Invoke(element, capture: false);
    }

    /// <summary>Works out onMouseEnter and onMouseLeave, which neither bubble nor fire when moving between children.</summary>
    /// <param name="kind">"mouse" or "pointer".</param>
    public void DispatchEnterLeave(string kind, Fiber? from, Fiber? to, IJsObject native)
    {
        var left = PathFrom(from);
        var entered = PathFrom(to);
        var leave = new Run(root, kind + "leave", native);
        foreach (var element in left.Except(entered)) leave.Invoke(element, capture: false);
        var enter = new Run(root, kind + "enter", native);
        foreach (var element in entered.Except(left).Reverse()) enter.Invoke(element, capture: false);
    }

    /// <summary>The elements from the target up.</summary>
    private static List<Fiber> PathFrom(Fiber? target)
    {
        var path = new List<Fiber>();
        for (var fiber = target; fiber is not null; fiber = fiber.Parent)
            if (fiber.Kind == FiberKind.Host) path.Add(fiber);
        return path;
    }

    /// <summary>One event on its way. The handlers that want the same event type share one object.</summary>
    private sealed class Run(Root root, string type, IJsObject native)
    {
        private readonly Dictionary<Type, Event> _events = [];

        public void Invoke(Fiber element, bool capture)
        {
            if (_events.Values.Any(e => e.IsPropagationStopped)) return;
            if (element.CommittedProps?.Handlers.GetValueOrDefault((type, capture)) is not { } binding || IsDisabled(element)) return;

            if (!_events.TryGetValue(binding.EventType, out var e))
            {
                e = _events[binding.EventType] = binding.Read(native);
                e.Type = type switch { "focusin" => "focus", "focusout" => "blur", _ => type };
            }
            e.CurrentTarget = new DomElement(root.GetNode(element.NodeId));
            try
            {
                if (binding.Invoke(e) is { } task) ReportFailure(task);
            }
            catch (Exception error) { root.ReportUnhandled(error); }
            finally { e.CurrentTarget = null; }
        }

        /// <summary>A disabled button doesn't react to the mouse, not even when a child of it was clicked.</summary>
        private bool IsDisabled(Fiber element) =>
            (type.StartsWith("mouse", StringComparison.Ordinal) || type is "click" or "dblclick")
            && DisabledTags.Contains(element.Tag) && element.CommittedProps!.Attributes.GetValueOrDefault("disabled") is not null;

        private async void ReportFailure(Task task)
        {
            try { await task; }
            catch (Exception error) { root.ReportUnhandled(error); }
        }
    }
}
