using CounterSample;

namespace Csx.Tests;

/// <summary>The renderer's scheduling and state. DOM operations themselves are checked in a browser.</summary>
public class RootTests
{
    private sealed record NoProps : PropsBase;

    private static Setter<int>? _set;
    private static int _renders;

    private sealed class Probe : IComponent<NoProps>
    {
        public static Node? Render(NoProps props)
        {
            _renders++;
            (var value, _set) = State.UseState(0);
            return Html.button(new() { onClick = Html.onClick.Of(() => { _set.Update(v => v + 1); _set.Update(v => v + 1); }) }, $"value {value}");
        }

        public static Element Create(object? key = null) => new ComponentElement<Probe, NoProps>(new(), key);
    }

    private readonly FakeHost _host = new();
    private readonly Root _root;

    public RootTests()
    {
        _renders = 0;
        _root = new(_host);
    }

    [Fact]
    public void Counter_counts()
    {
        _root.Render(Counter.Create());
        _root.Dispatch([1], new MouseEvent());
        _root.Dispatch([2], new MouseEvent()); // each commit gives the button a new handler id
        Assert.Equal(3, _host.Commits.Count);
        // A one-character text node: length 1, then the digit.
        Assert.Contains("\u0001\0\0\00", _host.Commits[0]);
        Assert.Contains("\u0001\0\0\02", _host.Commits[2]);
    }

    [Fact]
    public void Updates_in_one_event_render_once()
    {
        _root.Render(Probe.Create());
        _root.Dispatch([1], new MouseEvent());
        Assert.Equal(2, _renders);
        Assert.Equal(0, _host.Scheduled);
        Assert.Contains("value 2", _host.Commits[^1]);
    }

    [Fact]
    public void Updates_outside_an_event_are_scheduled_once()
    {
        _root.Render(Probe.Create());
        _set!(5);
        _set!(6);
        Assert.Equal(1, _host.Scheduled);
        _root.Flush();
        Assert.Contains("value 6", _host.Commits[^1]);
    }

    [Fact]
    public void Setting_an_equal_value_does_not_render()
    {
        _root.Render(Probe.Create());
        _set!(0);
        Assert.Equal(0, _host.Scheduled);
    }

    [Fact]
    public void Keyed_components_keep_their_state_when_they_move()
    {
        _root.Render(Html.div(null, Probe.Create("a"), Probe.Create("b")));
        _set!(7); // b, which rendered last
        _root.Render(Html.div(null, Probe.Create("b"), Probe.Create("a")));
        var html = _host.Commits[^1];
        Assert.True(html.IndexOf("value 7") < html.IndexOf("value 0"));
    }

    [Fact]
    public void A_throwing_handler_does_not_lose_updates()
    {
        _root.Render(Html.div(new() { onClick = Html.onClick.Of(void () => throw new FormatException()) }, Probe.Create()));
        _root.Dispatch([1, 2], new MouseEvent());
        Assert.IsType<FormatException>(Assert.Single(_host.Errors));
        Assert.Contains("value 2", _host.Commits[^1]);
    }

    private static Task Fail(MouseEvent e) => throw new FormatException();

    [Fact]
    public async Task Every_handler_shape_is_called_with_the_event()
    {
        List<string> calls = [];
        var gate = new TaskCompletionSource();
        void Group(MouseEvent e) => calls.Add($"group {e.ClientX}");
        Handler<MouseEvent>? forwarded = Html.onClick.Of(e => calls.Add($"forwarded {e.ClientX}"));
        _root.Render(Html.div(null,
            Html.p(new() { onClick = Html.onClick.Of(() => calls.Add("plain")) }),
            Html.p(new() { onClick = Html.onClick.Of(e => calls.Add($"event {e.ClientX}")) }),
            Html.p(new() { onClick = Html.onClick.Of(async () => { await gate.Task; calls.Add("async"); }) }),
            Html.p(new() { onClick = Html.onClick.Of(async e => { await gate.Task; calls.Add($"async {e.ClientX}"); }) }),
            Html.p(new() { onClick = Html.onClick.Of(Group) }),
            Html.p(new() { onClick = Html.onClick.Of(forwarded) }),
            Html.p(new() { onClick = null })));

        _root.Dispatch([1, 2, 3, 4, 5, 6, 7], new MouseEvent { ClientX = 9 });
        Assert.Equal(["plain", "event 9", "group 9", "forwarded 9"], calls);
        gate.SetResult();
        for (var i = 0; i < 100 && calls.Count < 6; i++) await Task.Delay(10);
        Assert.Equal(["async", "async 9"], calls.Skip(4).Order());
    }

    [Fact]
    public async Task A_failing_async_handler_is_reported()
    {
        _root.Render(Html.div(null,
            Html.p(new() { onClick = Html.onClick.Of(async () => { await Task.Yield(); throw new FormatException(); }) }),
            Html.p(new() { onClick = Html.onClick.Of(Fail) })));
        _root.Dispatch([1, 2], new MouseEvent());
        for (var i = 0; i < 100 && _host.Errors.Count < 2; i++) await Task.Delay(10);
        Assert.Equal(2, _host.Errors.Count);
        Assert.All(_host.Errors, error => Assert.IsType<FormatException>(error));
    }
}
