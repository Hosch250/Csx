using static Fibra.State;

namespace Fibra.Tests;

/// <summary>UseTransition, UseDeferredValue, and rendering that stops and starts over.</summary>
public class TransitionTests
{
    /// <summary>Stops after every fiber, so that a test can do something in between.</summary>
    private readonly FakeHost _host = new() { Tick = TimeSpan.FromMilliseconds(5) };
    private readonly List<string> _log = [];

    private Setter<int> _setSlow = null!;
    private Setter<int> _setFast = null!;
    private TransitionStarter _start = null!;

    private Element Row(int value, int i) => Probe.Create(() =>
    {
        UseEffect(() => { _log.Add($"mount {i}"); return () => _log.Add($"unmount {i}"); }, Deps.Once);
        return $"{value}";
    });

    /// <summary>Shows "pending fast:slow,slow,slow".</summary>
    private Element Page() => Probe.Create(() =>
    {
        (var fast, _setFast) = UseState(0);
        (var slow, _setSlow) = UseState(0);
        (var isPending, _start) = UseTransition();
        return Html.div(null, isPending ? "pending " : "", $"{fast}:",
            Html.Child(Enumerable.Range(0, 3).Select(i => Html.p(new() { key = i }, Row(slow, i)))));
    });

    private static string Shown(string start, int slow) => $"<div>{start}<p>{slow}</p><p>{slow}</p><p>{slow}</p></div>";

    [Fact]
    public void The_old_page_stays_until_a_transition_is_done()
    {
        _host.Render(Page());
        _start(() => _setSlow(1));
        Assert.Equal(Shown("0:", 0), _host.Html);
        _host.Root.Flush();
        Assert.Equal(Shown("pending 0:", 0), _host.Html);
        for (var i = 0; i < 4; i++) Assert.Equal(Shown("pending 0:", 0), _host.ContinueTransition());
        var commits = _host.Commits;
        Assert.Equal(Shown("0:", 1), _host.Settle());
        Assert.Equal(commits + 1, _host.Commits);
        Assert.False(_host.HasTransition);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(5)]
    [InlineData(9)]
    public void An_urgent_update_comes_first_and_the_transition_starts_over(int slices)
    {
        _host.Render(Page());
        _host.Settle();
        _start(() => _setSlow(1));
        _host.Root.Flush();
        for (var i = 0; i < slices; i++) _host.ContinueTransition();
        _setFast(1);
        _host.Root.Flush();
        Assert.Equal(Shown("pending 1:", 0), _host.Html);
        Assert.Equal(Shown("1:", 1), _host.Settle());
        Assert.Equal(["mount 0", "mount 1", "mount 2"], _log);
    }

    [Fact]
    public void Updates_of_one_state_keep_their_order()
    {
        Setter<string>? set = null;
        _host.Render(Probe.Create(() => { (var text, set) = UseState(""); return $"[{text}]"; }));
        StartTransition(() => set!.Update(t => t + "a"));
        set!.Update(t => t + "b");
        StartTransition(() => set!.Update(t => t + "c"));
        _host.Root.Flush();
        Assert.Equal("[b]", _host.Html);
        Assert.Equal("[abc]", _host.Settle());
        set!.Update(t => t + "d");
        Assert.Equal("[abcd]", _host.Settle());
    }

    [Fact]
    public void A_list_changed_in_place_gets_each_change_once()
    {
        Setter<List<int>>? set = null;
        _host.Render(Probe.Create(() =>
        {
            (var list, set) = UseState([], StateComparer.AlwaysChanged<List<int>>());
            return string.Join(",", list);
        }));
        StartTransition(() => set!.Update(l => { l.Add(1); return l; }));
        set!.Update(l => { l.Add(2); return l; });
        Assert.Equal("1,2", _host.Settle());
    }

    [Fact]
    public void Reducers_work_in_transitions()
    {
        Action<int>? dispatch = null;
        _host.Render(Probe.Create(() => { (var sum, dispatch) = UseReducer((int s, int a) => s * 10 + a, 0); return sum; }));
        StartTransition(() => dispatch!(1));
        dispatch!(2);
        _host.Root.Flush();
        Assert.Equal("2", _host.Html);
        Assert.Equal("12", _host.Settle());
    }

    [Fact]
    public void An_event_between_two_slices_sees_the_page_as_it_is()
    {
        Setter<int>? set = null;
        List<int> seen = [];
        var element = Probe.Create(() =>
        {
            (var n, set) = UseState(0);
            var memo = UseMemo(() => n * 10, [n]);
            return Html.div(null, Html.button(new() { onClick = Html.onClick.Of(() => seen.Add(memo)) }, "ok"), n == 0 ? Item.Create("old") : null);
        });
        _host.Render(element);
        StartTransition(() => set!(1));
        for (var i = 0; i < 3; i++) _host.ContinueTransition();
        _host.Click("ok");
        _host.Click("old"); // The transition has removed it already, but it's still on the page.
        Assert.Equal("<div><button>ok</button><button>old1</button></div>", _host.Html);
        Assert.Equal("<div><button>ok</button></div>", _host.Settle());
        _host.Click("ok");
        Assert.Equal([0, 10], seen);
    }

    [Fact]
    public void A_transition_that_is_always_interrupted_ends_anyway()
    {
        _host.Render(Page());
        _start(() => _setSlow(1));
        for (var i = 1; i < 2000 && _host.Html.Contains("<p>0"); i++)
        {
            _setFast(i);
            _host.Root.Flush();
            _host.ContinueTransition();
        }
        Assert.Contains("<p>1</p>", _host.Html);
    }

    [Fact]
    public async Task An_async_transition_is_pending_until_its_task_is_done()
    {
        _host.Render(Page());
        var wait = new TaskCompletionSource();
        var done = new TaskCompletionSource();
        _start.Async(async () =>
        {
            _setSlow(1);
            await wait.Task;
            _setSlow(2); // still in the transition
            done.SetResult();
        });
        Assert.Equal(Shown("pending 0:", 1), _host.Settle());
        wait.SetResult();
        await done.Task;
        _host.Root.Flush();
        Assert.Equal(Shown("pending 0:", 1), _host.Html);
        Assert.Equal(Shown("0:", 2), _host.Settle());
    }

    [Fact]
    public void An_error_in_an_async_transition_goes_to_the_boundary()
    {
        TransitionStarter? start = null;
        _host.Render(ErrorBoundary.Create((error, _) => error.Message, children: [Probe.Create(() => { (_, start) = UseTransition(); return "ok"; })]));
        start!.Async(() => throw new FormatException("bad"));
        Assert.Equal("bad", _host.Settle());
    }

    [Fact]
    public void An_error_in_a_handler_ends_the_transition()
    {
        _host.Render(Page());
        Assert.Throws<FormatException>(() => _start(() => { _setSlow(1); throw new FormatException(); }));
        Assert.Equal(Shown("0:", 1), _host.Settle());
    }

    [Fact]
    public void An_error_while_a_transition_renders_shows_the_fallback_when_its_done()
    {
        Setter<int>? set = null;
        List<Exception> caught = [];
        _host.Render(ErrorBoundary.Create((error, _) => error.Message, caught.Add, children: [Probe.Create(() =>
        {
            (var n, set) = UseState(0);
            return Html.p(null, Probe.Create(() => n == 0 ? "ok" : throw new FormatException("bad")), Html.b(null));
        })]));
        StartTransition(() => set!(1));
        _host.ContinueTransition();
        Assert.Equal("<p>ok<b></b></p>", _host.Html);
        Assert.Equal("bad", _host.Settle());
        Assert.Single(caught);
    }

    [Fact]
    public void Without_a_boundary_an_error_in_a_transition_unmounts_the_root()
    {
        Setter<int>? set = null;
        _host.Render(Probe.Create(() => { (var n, set) = UseState(0); return n == 0 ? "ok" : throw new FormatException("bad"); }));
        StartTransition(() => set!(1));
        Assert.Equal("", _host.Settle());
        Assert.IsType<FormatException>(Assert.Single(_host.Errors));
        Assert.Equal("again", _host.Render("again"));
    }

    [Fact]
    public void A_deferred_value_follows_in_a_transition()
    {
        Setter<string>? set = null;
        List<string> rendered = [];
        _host.Render(Probe.Create(() =>
        {
            (var text, set) = UseState("");
            var deferred = UseDeferredValue(text);
            rendered.Add($"{text}/{deferred}");
            return Html.p(null, text, "/", deferred);
        }));
        set!("a");
        _host.Root.Flush();
        Assert.Equal("<p>a/</p>", _host.Html);
        set!("ab"); // before the transition ran
        _host.Root.Flush();
        Assert.Equal("<p>ab/</p>", _host.Html);
        Assert.Equal("<p>ab/ab</p>", _host.Settle());
        Assert.Equal(["/", "a/", "ab/", "ab/ab"], rendered);
        StartTransition(() => set!("c")); // no need to wait twice
        Assert.Equal("<p>c/c</p>", _host.Settle());
        Assert.Equal("c/c", rendered[^1]);
        Assert.Equal(5, rendered.Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_deferred_value_can_have_one_to_start_with(bool inTransition)
    {
        Setter<bool>? show = null;
        List<string> rendered = [];
        _host.Render(Probe.Create(() =>
        {
            (var isShown, show) = UseState(false);
            return isShown ? Probe.Create(() => { var text = UseDeferredValue("list", "empty"); rendered.Add(text); return text; }) : null;
        }));
        if (inTransition) StartTransition(() => show!(true));
        else show!(true);
        Assert.Equal("list", _host.Settle());
        Assert.Equal(["empty", "list"], rendered);
    }

    [Fact]
    public void State_set_while_rendering_in_a_transition_renders_again_at_once()
    {
        Setter<int>? set = null;
        _host.Render(Probe.Create(() =>
        {
            (var n, set) = UseState(0);
            var (last, setLast) = UseState(0);
            if (last != n) setLast(n);
            return $"{n}:{last}";
        }));
        StartTransition(() => set!(1));
        var commits = _host.Commits;
        Assert.Equal("1:1", _host.Settle());
        Assert.Equal(commits + 1, _host.Commits);
    }

    [Fact]
    public void A_store_that_changes_during_a_transition_never_shows_two_values()
    {
        var value = 0;
        Action? changed = null;
        Func<Action, Action> subscribe = check => { changed += check; return () => changed -= check; };
        Element Reader() => Probe.Create(() => UseSyncExternalStore(subscribe, () => value));
        Setter<int>? set = null;
        _host.Render(Probe.Create(() => { (var n, set) = UseState(0); return Html.p(null, n, Reader(), Reader(), Reader()); }));
        _host.Settle();
        StartTransition(() => set!(1));
        for (var i = 0; i < 4; i++) _host.ContinueTransition();
        value = 7;
        StartTransition(() => changed!());
        _host.Root.Flush();
        Assert.Equal("<p>0777</p>", _host.Html);
        Assert.Equal("<p>1777</p>", _host.Settle());
    }

    [Fact]
    public void Unmounting_drops_the_transition()
    {
        _host.Render(Page());
        _start(() => _setSlow(1));
        for (var i = 0; i < 5; i++) _host.ContinueTransition();
        _host.Root.Unmount();
        Assert.Equal("", _host.Settle());
        _start(() => _setSlow(2));
        Assert.Equal("", _host.Settle());
    }
}
