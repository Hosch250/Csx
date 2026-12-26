using System.Globalization;

namespace Fibra;

/// <summary>Matches a fiber's children with a new list of nodes: React's algorithm, with keys.</summary>
internal static class ChildReconciler
{
    public static void Reconcile(Fiber parent, IReadOnlyList<Node?> nodes)
    {
        var values = new object?[nodes.Count];
        for (var i = 0; i < values.Length; i++) values[i] = Normalize(parent, nodes[i]);
        new Pass(parent, values).Run();
    }

    /// <summary>Removes every child, so that the next reconciliation starts from nothing.</summary>
    public static void RemoveAll(Fiber parent)
    {
        for (var child = parent.Child; child is not null; child = child.Sibling) Remove(parent, child);
        parent.Child = null;
    }

    public static void Remove(Fiber parent, Fiber child)
    {
        child.MarkRemoved();
        // One that never got to the page needs no cleaning up.
        if (child.IsMounted) parent.AddDeletion(child);
    }

    /// <summary>Null for nothing, a string, an Element, or a list.</summary>
    private static object? Normalize(Fiber parent, Node? node) => node?.Value switch
    {
        null or "" => null,
        string or Element => node.Value.Value,
        char character => character.ToString(),
        IFormattable number => number.ToString(null, CultureInfo.CurrentCulture),
        Children children => children.ToArray(), // written in a tag, so their order is fixed
        IEnumerable<Node> list => CheckKeys(parent, list.Select(item => (Node?)item)),
        IEnumerable<Node?> list => CheckKeys(parent, list),
        IEnumerable<Element?> list => CheckKeys(parent, list.Select(item => (Node?)item)),
        var other => throw new InvalidOperationException($"Can't render a {other.GetType()}."),
    };

    private static Node?[] CheckKeys(Fiber parent, IEnumerable<Node?> list)
    {
        var nodes = list.ToArray();
        parent.Root.MissingKeys.Check(parent, nodes);
        return nodes;
    }

    private static (FiberKind Kind, object? Type) Identify(object value) => value switch
    {
        string => (FiberKind.Text, null),
        IReadOnlyList<Node?> => (FiberKind.Fragment, null),
        IntrinsicElement element => (FiberKind.Host, element.Tag),
        ComponentElement element => (FiberKind.Component, element.ComponentType),
        ContextElement element => (FiberKind.Context, element.Context),
        Portal portal => (FiberKind.Portal, portal.Target),
        LazyElement element => (FiberKind.Lazy, element.Component),
        ErrorBoundary => (FiberKind.ErrorBoundary, null),
        Suspense => (FiberKind.Suspense, null),
        _ => throw new InvalidOperationException($"Can't render a {value.GetType()}."),
    };

    private ref struct Pass(Fiber parent, object?[] values)
    {
        private Fiber? _previous;
        /// <summary>The highest old position among the children kept in place so far.</summary>
        private int _lastPlaced;

        public void Run()
        {
            var old = parent.Child;
            parent.Child = null;
            var index = 0;

            // As long as the keys match, the children pair up in order.
            while (old is not null && index < values.Length)
            {
                var isGap = old.Index > index; // the old child at this position rendered nothing
                var value = values[index];
                if (value is null)
                {
                    if (!isGap)
                    {
                        if (old.Key is not null) break;
                        Remove(parent, old);
                        old = old.Sibling;
                    }
                    index++;
                    continue;
                }
                if (isGap ? KeyOf(value) is not null : !Equals(KeyOf(value), old.Key)) break;

                var next = isGap ? old : old.Sibling;
                var fiber = Match(isGap ? null : old, value);
                if (!isGap && fiber != old) Remove(parent, old);
                Place(fiber, index++);
                old = next;
            }

            if (index < values.Length && old is not null) PlaceByKey(old, index);
            else if (index < values.Length) PlaceNew(index);
            else for (; old is not null; old = old.Sibling) Remove(parent, old);
        }

        private void PlaceNew(int index)
        {
            HashSet<object>? keys = null;
            for (; index < values.Length; index++)
            {
                if (values[index] is not { } value) continue;
                if (DevelopmentWarnings.AreOn && KeyOf(value) is { } key && !(keys ??= []).Add(key)) WarnAboutDuplicate(key);
                Place(Match(null, value), index);
            }
        }

        private void PlaceByKey(Fiber old, int index)
        {
            var remaining = new Dictionary<(bool IsKey, object), Fiber>();
            for (Fiber? fiber = old, next; fiber is not null; fiber = next)
            {
                next = fiber.Sibling;
                if (!remaining.TryAdd(SlotOf(fiber.Key, fiber.Index), fiber)) Remove(parent, fiber);
            }

            HashSet<object>? keys = null;
            for (; index < values.Length; index++)
            {
                if (values[index] is not { } value) continue;
                var key = KeyOf(value);
                if (DevelopmentWarnings.AreOn && key is not null && !(keys ??= []).Add(key)) WarnAboutDuplicate(key);
                var slot = SlotOf(key, index);
                var match = remaining.GetValueOrDefault(slot);
                var fiber = Match(match, value);
                if (fiber == match) remaining.Remove(slot);
                Place(fiber, index);
            }
            foreach (var fiber in remaining.Values) Remove(parent, fiber);
        }

        /// <summary>A child without a key is matched by its position.</summary>
        private static (bool IsKey, object) SlotOf(object? key, int index) => key is null ? (false, index) : (true, key);

        private static object? KeyOf(object value) => (value as Element)?.Key;

        /// <summary>The old fiber when it can be kept, or else a new one.</summary>
        private readonly Fiber Match(Fiber? old, object value)
        {
            var (kind, type) = Identify(value);
            var fiber = old is not null && old.Kind == kind && Equals(old.Type, type)
                ? old : new Fiber(parent.Root, kind, type, KeyOf(value), parent);
            fiber.Pending = value;
            return fiber;
        }

        private void Place(Fiber fiber, int index)
        {
            // The children whose old positions keep rising can stay where they are; the others move.
            if (!fiber.IsMounted || fiber.Index < _lastPlaced) fiber.NeedsPlacement = true;
            else _lastPlaced = fiber.Index;

            fiber.Index = index;
            fiber.Sibling = null;
            if (_previous is null) parent.Child = fiber;
            else _previous.Sibling = fiber;
            _previous = fiber;
        }

        private readonly void WarnAboutDuplicate(object key) =>
            parent.Root.Warn($"Two children have the same key, \"{key}\". Keys must be unique among siblings, or children may be lost or mixed up.");
    }
}
