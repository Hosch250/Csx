namespace Fibra;

/// <summary>
/// The intrinsic elements, their props and their events (spec 5.4). Names follow React's DOM names, not C# conventions.
/// Generated/ comes from tools/catalog.
/// </summary>
public static partial class Html
{
    /// <summary>
    /// What a child hole lowers to: Child(expr). A call and not a cast to Node, because a cast from object would compile
    /// and then fail at runtime. Lists are copied, so a lazy query runs here and not later, in the renderer.
    /// Children stay as they are, because the renderer only expects keys in other lists.
    /// </summary>
    public static Node? Child(Node? child) => child?.Value switch
    {
        Children => child,
        IEnumerable<Node> list => list.ToArray(),
        IEnumerable<Node?> list => list.ToArray(),
        IEnumerable<Element?> list => list.ToArray(),
        _ => child,
    };

    private static IntrinsicElement Create(string tag, ElementProps? props, Node?[] children) =>
        new(tag, props?.key, props, children);
}

/// <summary>Renders its children into another DOM element, such as Document.Body (spec 5.10).</summary>
public sealed class Portal : Element
{
    private Portal(object? key) : base(key) { }

    public required Browser.DomElement Target { get; init; }
    public required Children Children { get; init; }

    public static Element Create(Browser.DomElement target, Children children = default, object? key = null) =>
        new Portal(key) { Target = target, Children = children };
}
