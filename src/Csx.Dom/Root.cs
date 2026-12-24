using System.Globalization;

namespace Csx;

/// <summary>What a root needs from the page.</summary>
internal interface IDomHost
{
    /// <summary>Replaces the container's content with the result of the operations.</summary>
    void Commit(byte[] operations);

    /// <summary>Calls <see cref="Root.Flush"/> soon, after the current code finishes.</summary>
    void ScheduleFlush();

    /// <summary>Reports an exception from an event handler.</summary>
    void ReportError(Exception error);
}

/// <summary>
/// The spike's renderer. It has no diffing: every update renders the whole tree and replaces the DOM.
/// The fiber reconciler (spec 7.1) replaces this class.
/// </summary>
public sealed class Root : IDispatcher
{
    private readonly IDomHost _host;
    private Node? _tree;

    // Hook state by the component's position in the tree. It stands in for fibers.
    private Dictionary<string, List<object>> _hooks = [];
    private Dictionary<int, Func<Event, Task?>> _handlers = [];
    // Never reused across commits, so an event for a replaced node can't reach a new handler.
    private int _lastHandler;

    private bool _dirty;
    private bool _batching;
    private bool _rendering;

    // Only set while rendering.
    private List<object> _currentHooks = [];
    private int _hookIndex;

    internal Root(IDomHost host) => _host = host;

    public void Render(Node? tree)
    {
        _tree = tree;
        _dirty = true;
        Flush();
    }

    /// <summary>Runs the handlers for one event, innermost first, then renders at most once.</summary>
    internal void Dispatch(int[] handlers, Event e)
    {
        _batching = true;
        try
        {
            foreach (var id in handlers)
            {
                if (!_handlers.TryGetValue(id, out var handler)) continue;
                try
                {
                    if (handler(e) is { } task) ReportFailure(task);
                }
                catch (Exception error) { _host.ReportError(error); }
            }
        }
        finally { _batching = false; }

        Flush();
    }

    private async void ReportFailure(Task task)
    {
        try { await task; }
        catch (Exception error) { _host.ReportError(error); }
    }

    internal void Flush()
    {
        if (!_dirty) return;
        _dirty = false;

        var pass = new Pass();
        var previous = Dispatcher.Current;
        Dispatcher.Current = this;
        _rendering = true;
        try { RenderNode(_tree, DomBuffer.Container, "", pass); }
        finally
        {
            _rendering = false;
            Dispatcher.Current = previous;
        }

        // Only reached when rendering succeeded. Otherwise the old DOM and its handlers stay in place.
        _hooks = pass.Hooks;
        _handlers = pass.Handlers;
        _host.Commit(pass.Buffer.ToArray());
    }

    private sealed class Pass
    {
        public readonly DomBuffer Buffer = new();
        public readonly Dictionary<string, List<object>> Hooks = [];
        public readonly Dictionary<int, Func<Event, Task?>> Handlers = [];
        public int LastNode = DomBuffer.Container;
    }

    private void RenderNode(Node? node, int parent, string path, Pass pass)
    {
        switch (node?.Value)
        {
            case null:
                break;
            case string text:
                RenderText(text, parent, pass);
                break;
            case char character:
                RenderText(character.ToString(), parent, pass);
                break;
            case IFormattable number:
                RenderText(number.ToString(null, CultureInfo.CurrentCulture), parent, pass);
                break;
            case IEnumerable<Node> list:
                RenderList(list.Select(item => (Node?)item), parent, path, pass);
                break;
            case IEnumerable<Node?> list:
                RenderList(list, parent, path, pass);
                break;
            case IEnumerable<Element?> list:
                RenderList(list.Select(item => (Node?)item), parent, path, pass);
                break;
            case ComponentElement component:
                path += $"<{component.ComponentType.FullName}>";
                RenderNode(RenderComponent(component, path, pass), parent, path, pass);
                break;
            case IntrinsicElement element:
                RenderIntrinsic(element, parent, path + $"<{element.Tag}>", pass);
                break;
            case var other:
                throw new InvalidOperationException($"Can't render a {other.GetType()}.");
        }
    }

    private static void RenderText(string text, int parent, Pass pass)
    {
        var id = ++pass.LastNode;
        pass.Buffer.CreateText(id, text);
        pass.Buffer.Append(parent, id);
    }

    private void RenderList(IEnumerable<Node?> items, int parent, string path, Pass pass)
    {
        var index = 0;
        foreach (var item in items)
        {
            var segment = item?.Value is Element { Key: { } key } ? $"/key:{key}" : $"/{index}";
            RenderNode(item, parent, path + segment, pass);
            index++;
        }
    }

    private Node? RenderComponent(ComponentElement component, string path, Pass pass)
    {
        _currentHooks = _hooks.TryGetValue(path, out var hooks) ? hooks : [];
        _hookIndex = 0;
        if (!pass.Hooks.TryAdd(path, _currentHooks))
            throw new InvalidOperationException($"Two siblings have the same key: {path}");
        return component.Render();
    }

    private void RenderIntrinsic(IntrinsicElement element, int parent, string path, Pass pass)
    {
        var id = ++pass.LastNode;
        pass.Buffer.CreateElement(id, element.Tag);
        if (element.Props is Html.HtmlProps props)
        {
            foreach (var (name, value) in props.Attributes) pass.Buffer.SetAttribute(id, name, value);
            foreach (var (type, handler) in props.Handlers)
            {
                pass.Handlers[++_lastHandler] = handler;
                pass.Buffer.SetHandler(id, type, _lastHandler);
            }
        }

        RenderList(element.Children, id, path, pass);
        pass.Buffer.Append(parent, id);
    }

    (T value, Setter<T> set) IDispatcher.UseState<T>(T initial)
    {
        if (_hookIndex == _currentHooks.Count) _currentHooks.Add(new StateCell<T>(initial, OnStateChanged));
        if (_currentHooks[_hookIndex++] is not StateCell<T> cell)
            throw new InvalidOperationException("Hooks must be called in the same order on every render.");
        return (cell.Value, cell.Set);
    }

    private void OnStateChanged()
    {
        if (_rendering) throw new NotSupportedException("Setting state while rendering isn't supported yet.");
        if (_dirty) return;
        _dirty = true;
        if (!_batching) _host.ScheduleFlush();
    }
}
