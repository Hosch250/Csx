using static Fibra.State;

namespace Fibra.Tests;

/// <summary>Random trees and updates. However often a transition is interrupted, the page must end up like one that was never.</summary>
public class TransitionFuzzTests
{
    private sealed record Setters(Setter<int[]> Order, Setter<int> Shared, Dictionary<int, Setter<int>> Own);

    /// <summary>Keyed rows that move, come and go, with state of their own, a context, a memo and effects.</summary>
    private static Element Tree(Setters?[] setters, List<string> log) => Probe.Create(() =>
    {
        var (order, setOrder) = UseState<int[]>(() => [1, 2, 3]);
        var (shared, setShared) = UseState(0);
        var own = UseRef(new Dictionary<int, Setter<int>>()).Current!;
        setters[0] = new(setOrder, setShared, own);
        return Html.div(null,
            new ContextElement<int>(typeof(TransitionFuzzTests), shared,
                [Html.ul(null, Html.Child(order.Select(id => Row(id, own, log))))], null),
            shared % 3 == 0 ? Html.b(null, "third") : shared % 3 == 1 ? "text" : null);
    });

    private static Element Row(int id, Dictionary<int, Setter<int>> own, List<string> log) => Probe.Create(() =>
    {
        var (count, setCount) = UseState(0);
        own[id] = setCount;
        var shared = Context.Read(typeof(TransitionFuzzTests), () => -1);
        var product = UseMemo(() => count * shared, [count, shared]);
        UseEffect(() => { log.Add($"+{id}:{count}"); return () => log.Add($"-{id}:{count}"); }, [count]);
        return Html.li(null, $"{id}:{count}:{product}", id % 2 == 0 ? Html.i(null, count) : null, count % 2 == 1 ? "odd" : null);
    }, key: id);

    [Fact]
    public void Interrupted_transitions_end_like_updates_that_were_never_interrupted()
    {
        for (var seed = 0; seed < 400; seed++) Run(seed);
    }

    private static void Run(int seed)
    {
        var random = new Random(seed);
        List<string> log = [], plainLog = [];
        Setters?[] setters = [null], plain = [null];
        var host = new FakeHost { Tick = TimeSpan.FromMilliseconds(5) };
        var expected = new FakeHost();
        host.Render(Tree(setters, log));
        expected.Render(Tree(plain, plainLog));

        for (var step = 0; step < 25; step++)
        {
            var update = RandomUpdate(random);
            if (random.Next(3) == 0) update(setters[0]!);
            else StartTransition(() => update(setters[0]!));
            update(plain[0]!);
            expected.Settle();

            if (random.Next(3) == 0) host.Root.Flush();
            for (var i = random.Next(25); i > 0; i--) host.ContinueTransition();
            if (random.Next(5) == 0) Check(step);
        }
        Check(25);
        host.Root.Unmount();
        // Each effect that ran was cleaned up, exactly once.
        Assert.Equal(log.Where(l => l[0] == '+').Select(l => l[1..]).Order(), log.Where(l => l[0] == '-').Select(l => l[1..]).Order());

        void Check(int step) => Assert.True(expected.Html == host.Settle(), $"Seed {seed}, step {step}:\n{expected.Html}\n{host.Html}");
    }

    private static Action<Setters> RandomUpdate(Random random)
    {
        var n = random.Next(1, 5);
        switch (random.Next(3))
        {
            case 0:
                var ids = Enumerable.Range(1, 6).ToArray();
                random.Shuffle(ids);
                // A row that leaves and comes back within one transition keeps its state. So only 1 and 2, which never leave, have any.
                var last = random.Next(1, 7);
                var order = ids.Where((id, i) => id <= 2 || i < last).ToArray();
                return s => s.Order(order);
            case 1: return s => s.Shared.Update(v => (v * 2 + n) % 1000);
            default:
                return s => s.Own[n % 2 + 1].Update(v => (v * 3 + n) % 100);
        }
    }
}
