using System.Runtime.CompilerServices;

namespace Fibra;

// Numbers that may be null, such as {text?.Length}. Node has no cases for them, because C# would then not know which one
// a plain number is. Here the low priority leaves plain numbers and null to Child(Node?).
public static partial class Html
{
    [OverloadResolutionPriority(-1)] public static Node? Child(int? child) => child is { } value ? value : default(Node?);
    [OverloadResolutionPriority(-1)] public static Node? Child(uint? child) => child is { } value ? value : default(Node?);
    [OverloadResolutionPriority(-1)] public static Node? Child(long? child) => child is { } value ? value : default(Node?);
    [OverloadResolutionPriority(-1)] public static Node? Child(ulong? child) => child is { } value ? value : default(Node?);
    [OverloadResolutionPriority(-1)] public static Node? Child(float? child) => child is { } value ? value : default(Node?);
    [OverloadResolutionPriority(-1)] public static Node? Child(double? child) => child is { } value ? value : default(Node?);
    [OverloadResolutionPriority(-1)] public static Node? Child(decimal? child) => child is { } value ? value : default(Node?);
    [OverloadResolutionPriority(-1)] public static Node? Child(char? child) => child is { } value ? value : default(Node?);

    // Lists that may be null, such as {isOpen ? rows.Select(…) : null}. Node has no cases for them, because then
    // "header != null" would be true for a prop with such a list. The priorities differ, so that {null} isn't ambiguous.
    [OverloadResolutionPriority(3)] public static Node? Child(IEnumerable<Element?>? child) => child is null ? default(Node?) : Child(new Node(child));
    [OverloadResolutionPriority(2)] public static Node? Child(IEnumerable<Node>? child) => child is null ? default(Node?) : Child(new Node(child));
    [OverloadResolutionPriority(1)] public static Node? Child(IEnumerable<Node?>? child) => child is null ? default(Node?) : Child(new Node(child));
}
