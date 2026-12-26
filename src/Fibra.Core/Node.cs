using System.Diagnostics.CodeAnalysis;

namespace Fibra;

/// <summary>
/// Anything renderable (spec 3.4). A union, because C# allows no user-defined conversion from an interface, and lists
/// are IEnumerable. Any other type, such as bool, doesn't convert. As a struct it needs "Node?" where null is written.
/// </summary>
public readonly union Node(
    string?, Element?, IEnumerable<Node>, IEnumerable<Node?>, IEnumerable<Element?>,
    char, int, uint, long, ulong, float, double, decimal)
{
    // C#'s own conversion wraps a null in a Node. Then "badge != null" is true for a badge from "isNew ? <Star/> : null".
    [return: NotNullIfNotNull(nameof(element))]
    public static implicit operator Node?(Element? element) => element is null ? default(Node?) : new Node(element);

    [return: NotNullIfNotNull(nameof(text))]
    public static implicit operator Node?(string? text) => text is null ? default(Node?) : new Node(text);
}
