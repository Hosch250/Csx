using Fibra.Browser;

namespace Fibra.Testing.Pages;

/// <summary>The renderer's side of a page, like wwwroot/host.js in a browser.</summary>
internal sealed class PageHost : IDomHost
{
    private readonly Page _page;
    private readonly Dictionary<int, PageNode> _nodes;
    private readonly Dictionary<PageNode, int> _ids = [];
    private readonly HashSet<string> _eventTypes = [];

    public PageHost(Page page)
    {
        _page = page;
        Container = new("div");
        page.Document.Body.Insert(Container, null);
        _nodes = new() { [DomBuffer.Container] = Container };
        Containers.Add(Container);
        Root = new(this);
    }

    public Root Root { get; }
    public PageNode Container { get; }
    /// <summary>Where the renderer listens: the root's element, and the targets of portals.</summary>
    public HashSet<PageNode> Containers { get; } = [];
    public List<Exception> Errors { get; } = [];
    public List<string> Warnings { get; } = [];

    /// <summary>Whether a component has a handler for an event of this React type.</summary>
    public bool Handles(string eventType) => _eventTypes.Contains(eventType);

    /// <summary>The id of the closest element that the renderer created, or 0.</summary>
    public int ClosestId(PageNode? node)
    {
        for (; node is not null; node = node.Parent)
            if (node.Tag != "" && _ids.TryGetValue(node, out var id)) return id;
        return 0;
    }

    public void Commit(byte[] operations)
    {
        var focused = new List<PageNode>();
        new CommitReader(operations, _nodes, (id, node) => { _nodes[id] = node; _ids[node] = id; }, _eventTypes, focused).Apply();
        foreach (var node in focused) _page.User.Focus(node);
    }

    public void ScheduleFlush() => _page.Loop.Post(Root.Flush);
    public void ScheduleEffects() => _page.Loop.Post(Root.Flush);

    public void ScheduleTransition() => _page.Loop.Post(Root.ContinueTransition);
    /// <summary>Stands still, so a transition renders without pauses, and a test never sees half of one.</summary>
    public TimeSpan Now => TimeSpan.Zero;

    public void RegisterContainer(int id, IJsObject element)
    {
        _nodes[id] = (PageNode)element;
        Containers.Add((PageNode)element);
    }

    public IJsObject GetNode(int id) => _nodes[id];
    public int GetId(IJsObject element) => element is PageNode node ? _ids.GetValueOrDefault(node) : 0;
    public void ReportError(Exception error) => Errors.Add(error);
    public void Warn(string message) => Warnings.Add(message);
}
