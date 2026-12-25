using Fibra.Browser;

namespace Fibra.Tests;

/// <summary>A page in memory, so the renderer can be tested without a browser.</summary>
internal sealed class FakeHost : IDomHost
{
    private readonly Dictionary<int, FakeNode> _nodes = new() { [DomBuffer.Container] = new() { Tag = "root" } };
    private readonly HashSet<(int Container, string Type)> _listeners = [];

    public Root Root { get; }
    public FakeNode Container => _nodes[DomBuffer.Container];
    public string Html => string.Concat(Container.Children.Select(child => child.Html));

    public int Commits { get; private set; }
    /// <summary>What the last commits did: "create", "insert", "move", "remove", "text", "attribute", "focus".</summary>
    public List<string> Operations { get; } = [];
    public int NodeCount => _nodes.Count;
    public List<Exception> Errors { get; } = [];
    public List<string> Warnings { get; } = [];
    public int Scheduled { get; private set; }
    public bool HasEffects { get; private set; }
    public bool HasTransition { get; private set; }
    /// <summary>How far the clock moves whenever the renderer looks at it. With 5 ms, a transition stops after every fiber.</summary>
    public TimeSpan Tick { get; set; }
    private TimeSpan _now;

    public FakeHost() => Root = new(this);

    public string Render(Node? tree)
    {
        Root.Render(tree);
        return Html;
    }

    /// <summary>Does what the browser would do next: scheduled renders, and the effects after painting.</summary>
    public string Settle()
    {
        var flushes = 0;
        do
        {
            HasEffects = false;
            Root.Flush();
            ContinueTransition();
            if (++flushes > 1000) throw new InvalidOperationException("The effects never settle.");
        } while (HasEffects || HasTransition);
        return Html;
    }

    /// <summary>Does the next slice of a transition.</summary>
    public string ContinueTransition()
    {
        if (!HasTransition) return Html;
        HasTransition = false;
        Root.ContinueTransition();
        return Html;
    }

    public FakeNode Find(string tag) => All(tag).First();
    /// <summary>In document order, and then those elsewhere, such as in portals.</summary>
    public IEnumerable<FakeNode> All(string tag) =>
        Container.Descendants.Concat(_nodes.Values).Distinct().Where(node => node.Tag == tag);

    /// <summary>Sends a browser event. Its "target" is the node.</summary>
    public FakeObject Dispatch(FakeNode target, string type, Dictionary<string, object?>? properties = null)
    {
        var native = new FakeObject { Properties = new(properties ?? []) { ["target"] = target } };
        if (_listeners.Any(l => l.Type == type)) Root.Dispatch(IdOf(target), type, native);
        return native;
    }

    public void Click(string text) => Dispatch(_nodes.Values.First(n => n.Tag == "button" && n.InnerText == text), "click");

    /// <summary>Types into a text box, as the browser does it: the value changes first, then the event comes.</summary>
    public void Type(FakeNode input, string text)
    {
        input.Value = text;
        Dispatch(input, "change");
    }

    public void MoveMouse(FakeNode? from, FakeNode? to) =>
        Root.DispatchEnterLeave("mouse", from is null ? 0 : IdOf(from), to is null ? 0 : IdOf(to), new FakeObject());

    public bool IsListening(FakeNode container, string type) => _listeners.Contains((IdOf(container), type));

    private int IdOf(FakeNode node) => _nodes.First(pair => pair.Value == node).Key;

    void IDomHost.Commit(byte[] operations)
    {
        Commits++;
        new CommitReader(operations, _nodes, _listeners, Operations).Apply();
    }

    void IDomHost.ScheduleFlush() => Scheduled++;
    void IDomHost.ScheduleEffects() => HasEffects = true;
    void IDomHost.ScheduleTransition() => HasTransition = true;
    TimeSpan IDomHost.Now => _now += Tick;
    void IDomHost.RegisterContainer(int id, IJsObject element) => _nodes[id] = (FakeNode)element;
    IJsObject IDomHost.GetNode(int id) => _nodes[id];
    int IDomHost.GetId(IJsObject element) => element is FakeNode node && _nodes.ContainsValue(node) ? IdOf(node) : 0;
    void IDomHost.ReportError(Exception error) => Errors.Add(error);
    void IDomHost.Warn(string message) => Warnings.Add(message);
}
