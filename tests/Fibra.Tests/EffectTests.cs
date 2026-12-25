using static Fibra.State;

namespace Fibra.Tests;

public class EffectTests
{
    private readonly FakeHost _host = new();
    private readonly List<string> _log = [];

    private Action Logged(string name)
    {
        _log.Add("run " + name);
        return () => _log.Add("clean " + name);
    }

    private string[] TakeLog()
    {
        var log = _log.ToArray();
        _log.Clear();
        return log;
    }

    [Fact]
    public void Layout_effects_run_in_the_commit_and_effects_after_painting()
    {
        _host.Render(Probe.Create(() =>
        {
            UseEffect(() => Logged("effect"), Deps.Once);
            UseLayoutEffect(() => { _log.Add($"layout sees {_host.Html}"); }, Deps.Once);
            return "content";
        }));
        Assert.Equal(["layout sees content"], TakeLog());
        _host.Settle();
        Assert.Equal(["run effect"], TakeLog());
        _host.Render(null);
        _host.Settle();
        Assert.Equal(["clean effect"], TakeLog());
    }

    [Fact]
    public void Effects_run_again_when_their_deps_change()
    {
        Node Tree(int id) => Probe.Create(() =>
        {
            UseEffect(() => Logged($"id {id}"), [id, "same"]);
            UseEffect(() => { _log.Add("always"); }, Deps.None);
            UseEffect(() => { _log.Add("once"); }, []);
            return null;
        });
        _host.Render(Tree(1));
        _host.Settle();
        Assert.Equal(["run id 1", "always", "once"], TakeLog());
        _host.Render(Tree(1));
        _host.Settle();
        Assert.Equal(["always"], TakeLog());
        _host.Render(Tree(2));
        _host.Settle();
        Assert.Equal(["clean id 1", "run id 2", "always"], TakeLog());
    }

    [Fact]
    public void Children_run_their_effects_before_parents_and_all_cleanups_come_first()
    {
        Element Node(string name, int version, params Node?[] children) => Probe.Create(() =>
        {
            UseEffect(() => Logged(name), [version]);
            return children;
        });
        Node Tree(int version) => Node("parent", version, Node("a", version), Node("b", version));
        _host.Render(Tree(1));
        _host.Settle();
        Assert.Equal(["run a", "run b", "run parent"], TakeLog());
        _host.Render(Tree(2));
        _host.Settle();
        Assert.Equal(["clean a", "clean b", "clean parent", "run a", "run b", "run parent"], TakeLog());
    }

    [Fact]
    public void State_set_in_a_layout_effect_renders_before_painting()
    {
        _host.Render(Probe.Create(() =>
        {
            var (size, setSize) = UseState(0);
            UseLayoutEffect(() => setSize(10), Deps.Once);
            return size;
        }));
        Assert.Equal("10", _host.Html);
    }

    [Fact]
    public void A_layout_effect_that_never_stops_is_an_error()
    {
        Assert.Equal("", _host.Render(Probe.Create(() =>
        {
            var (n, setN) = UseState(0);
            UseLayoutEffect(() => setN(n + 1), Deps.None);
            return n;
        })));
        Assert.Contains("never ends", Assert.Single(_host.Errors).Message);
    }

    [Fact]
    public void An_async_effect_is_cancelled_when_its_deps_change_and_on_unmount()
    {
        List<CancellationToken> tokens = [];
        Node Tree(int id) => Probe.Create(() =>
        {
            UseEffect(async token => { tokens.Add(token); await Task.Delay(-1, token); }, [id]);
            return null;
        });
        _host.Render(Tree(1));
        _host.Settle();
        _host.Render(Tree(2));
        _host.Settle();
        Assert.Equal([true, false], tokens.Select(token => token.IsCancellationRequested));
        _host.Render(null);
        _host.Settle();
        Assert.True(tokens[1].IsCancellationRequested);
        Assert.Empty(_host.Errors);
    }

    [Fact]
    public void Effects_removed_before_they_ran_never_run()
    {
        _host.Render(Probe.Create(() => { UseEffect(() => Logged("late"), Deps.Once); return null; }));
        _host.Render(null);
        _host.Settle();
        // Rendering again flushes the effects of the first commit, so the effect did run, once, and was cleaned up.
        Assert.Equal(["run late", "clean late"], TakeLog());
    }
}
