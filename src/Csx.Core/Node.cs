namespace Csx;

/// <summary>
/// Anything renderable (spec 3.4). A union, because C# allows no user-defined conversion from an interface, and lists
/// are IEnumerable. Any other type, such as bool, doesn't convert. As a struct it needs "Node?" where null is written.
/// </summary>
public union Node(
    string?, Element?, IEnumerable<Node>, IEnumerable<Node?>, IEnumerable<Element?>,
    char, int, uint, long, ulong, float, double, decimal);
