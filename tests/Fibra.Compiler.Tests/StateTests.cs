namespace Fibra.Compiler.Tests;

/// <summary>CSX1301 to CSX1304, and CSX1004: state and effects that go wrong only at run time.</summary>
public class StateTests
{
    private static Task Expect(string body, params string[] ids) => Harness.Expect($$"""
        static class Api { public static Task<int> Load() => Task.FromResult(1); public static void Later(Action a) { } }
        Node A(bool on, int id) {
          var (n, setN) = UseState(0);
          {{body}}
          return <p>{n}</p>;
        }
        """, ids);

    [Theory]
    [InlineData("Action a = () => { setN(n + 1); [|setN(n + 1)|]; };")]
    [InlineData("Action a = () => { setN(5); if (on) { [|setN(n + 1)|]; } };")]
    [InlineData("Action a = () => { setN(x => x + 1); [|setN(n * 2)|]; };")]
    [InlineData("Func<Task> a = async () => { await Task.Yield(); [|setN(n + 1)|]; };")]
    [InlineData("Func<Task> a = async () => [|setN(n + await Api.Load())|];")]
    [InlineData("Func<Task> a = async () => { if (await Api.Load() > 1) [|setN(n + 1)|]; };")]
    [InlineData("Func<Task> a = async () => { if (on) { await Task.Yield(); } [|setN(n + 1)|]; };")]
    [InlineData("Func<Task> a = async () => { while (on) { [|setN(n + 1)|]; await Task.Yield(); } };")]
    [InlineData("UseEffect(() => Window.SetInterval(() => [|setN(n + 1)|], 100), Deps.Once);")]
    [InlineData("UseEffect(() => Window.SetInterval(() => [|setN(n + id)|], 100), [id]);")]
    [InlineData("var f = UseCallback(() => [|setN(n + 1)|], []);")]
    public Task Reports_state_set_from_an_old_value(string body) => Expect(body, "CSX1303");

    [Theory]
    [InlineData("Action a = () => setN(n + 1);")]
    [InlineData("Action a = () => { if (on) setN(n + 1); else setN(n - 1); };")]
    [InlineData("Action a = () => { setN(1); setN(2); };")]
    [InlineData("Action a = () => { setN(n + 1); Api.Later(() => { }); };")]
    [InlineData("Func<Task> a = async () => { setN(n + 1); await Task.Yield(); };")]
    [InlineData("Func<Task> a = async () => { if (on) { await Task.Yield(); return; } setN(n + 1); };")]
    [InlineData("Func<Task> a = async () => { if (on) await Task.Yield(); else setN(n + 1); };")]
    [InlineData("Func<Task> a = async () => { await Task.Yield(); setN(id); setN(x => x + 1); };")]
    [InlineData("Func<Task> a = async () => { Func<Task> b = async () => await Task.Yield(); setN(n + 1); await b(); };")]
    [InlineData("var f = UseCallback(() => setN(n + 1), [n]);")]
    [InlineData("UseEffect(() => setN(n + 1), Deps.None);")]
    public Task Accepts_current_values(string body) => Expect(body);

    [Fact]
    public Task Missing_deps_besides_the_state_are_reported_too() => Expect(
        "var f = UseCallback(() => [|setN(n + id)|], [|[]|]);", "CSX1303", "CSX1003");

    [Fact]
    public Task Another_use_of_the_state_still_needs_it_in_the_deps() => Expect(
        "var f = UseCallback(() => { Console.Write(n); [|setN(n + 1)|]; }, [|[]|]);", "CSX1303", "CSX1003");

    [Fact]
    public async Task An_updater_cannot_be_async()
    {
        var result = await Harness.Compile(new() { ["A.csxm"] = "Node A() { var (n, setN) = UseState(0); Action a = () => setN(async x => { await Task.Yield(); return x; }); return <p>{n}</p>; }" });
        Assert.Contains("CSX1302", result.Diagnostics.Select(d => d.Id));
    }

    [Theory]
    [InlineData("var (p, start) = UseTransition(); Action a = () => start([|async|] () => { await Task.Yield(); setN(1); });")]
    [InlineData("Action a = () => StartTransition([|async|] () => { await Task.Yield(); setN(1); });")]
    [InlineData("Action a = () => State.StartTransition([|async|] () => await Task.Yield());")]
    public Task Reports_async_transitions_that_nothing_waits_for(string body) => Expect(body, "CSX1304");

    [Theory]
    [InlineData("var (p, start) = UseTransition(); Action a = () => start.Async(async () => { await Task.Yield(); setN(1); });")]
    [InlineData("var (p, start) = UseTransition(); Action a = () => start(() => { setN(1); Func<Task> f = async () => await Task.Yield(); });")]
    [InlineData("var (p, start) = UseTransition(); UseEffect(() => start(() => setN(1)), []);")]
    [InlineData("var slow = UseDeferredValue(n); Action a = () => StartTransition(() => setN(slow));")]
    public Task Accepts_transitions(string body) => Expect(body);

    [Theory]
    [InlineData("var (list, _) = [|UseState<List<int>>|]([]);")]
    [InlineData("var (list, _) = [|UseState|](() => new Dictionary<string, int>());")]
    [InlineData("var (list, _) = State.[|UseState|](new[] { 1 });")]
    [InlineData("var (list, _) = [|UseState<ISet<int>?>|](null);")]
    [InlineData("var (list, _) = [|UseReducer|]((List<int> l, int i) => l, new List<int>());")]
    [InlineData("var (list, _) = [|UseState<List<int>>|]([], null);")]
    [InlineData("var (list, _) = [|UseState<List<int>>|]([], EqualityComparer<List<int>>.Create((a, b) => a!.SequenceEqual(b!)));")]
    [InlineData("var never = EqualityComparer<List<int>>.Create((a, b) => false); var (list, _) = [|UseState|]([], never);")]
    [InlineData("var (list, _) = [|UseReducer|]((List<int> l, int i) => l, new List<int>(), EqualityComparer<List<int>>.Create((a, b) => false));")]
    public Task Reports_mutable_collections(string body) => Expect(body, "CSX1301");

    [Theory]
    [InlineData("var (list, _) = UseState<System.Collections.Immutable.ImmutableList<int>>([]);")]
    [InlineData("var (list, _) = UseState<IReadOnlyList<int>>([]);")]
    [InlineData("var list = UseRef(new List<int>());")]
    [InlineData("var (list, _) = UseState<List<int>>([], StateComparer.AlwaysChanged<List<int>>());")]
    [InlineData("var always = StateComparer.AlwaysChanged<List<int>>(); var (list, setList) = UseState([], always); Action a = () => setList(l => { l.Add(1); return l; });")]
    [InlineData("var (list, _) = UseState(comparer: StateComparer.AlwaysChanged<int[]>(), initial: () => new[] { 1 });")]
    [InlineData("var (list, _) = UseState<int[]?>(null, StateComparer.AlwaysChanged<int[]?>());")]
    [InlineData("var (list, _) = UseReducer((List<int> l, int i) => l, new List<int>(), StateComparer.AlwaysChanged<List<int>>());")]
    [InlineData("var same = EqualityComparer<System.Collections.Immutable.ImmutableArray<int>>.Create((a, b) => a.SequenceEqual(b)); var (ids, setIds) = UseState([], same);")]
    public Task Accepts_other_collections(string body) => Expect(body);

    [Theory]
    [InlineData("[|UseEffect|](async () => { await Task.Yield(); }, []);", "CSX1004")]
    [InlineData("[|UseLayoutEffect|](() => Task.Delay(1), []);", "CSX1004")]
    [InlineData("UseEffect(async cancel => { await Task.Delay(1, cancel); }, []);")]
    [InlineData("UseEffect(() => { }, []);")]
    public Task Async_effects_should_take_the_token(string body, params string[] ids) => Expect(body, ids);
}
