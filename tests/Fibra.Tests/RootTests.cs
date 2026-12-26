namespace Fibra.Tests;

/// <summary>Scheduling, state and event handlers.</summary>
public class RootTests
{
    private readonly FakeHost _host = new();
    private Setter<int>? _set;
    private int _renders;

    private Element Counter() => Probe.Create(() =>
    {
        _renders++;
        (var value, _set) = State.UseState(0);
        return Html.button(new() { onClick = Html.onClick.Of(() => { _set.Update(v => v + 1); _set.Update(v => v + 1); }) }, $"value {value}");
    });

    private void Click(int index = 0) => _host.Dispatch(_host.All("button").ElementAt(index), "click", new() { ["clientX"] = 9.0 });

    [Fact]
    public void Updates_in_one_event_render_once()
    {
        _host.Render(Counter());
        Click();
        Assert.Equal(2, _renders);
        Assert.Equal(0, _host.Scheduled);
        Assert.Contains("value 2", _host.Html);
    }

    [Fact]
    public void Updates_outside_an_event_are_scheduled_once()
    {
        _host.Render(Counter());
        _set!(5);
        _set!(6);
        Assert.Equal(1, _host.Scheduled);
        Assert.Contains("value 6", _host.Settle());
        Assert.Equal(2, _renders);
    }

    [Fact]
    public void Setting_an_equal_value_does_not_render()
    {
        _host.Render(Counter());
        _set!(0);
        Assert.Equal(0, _host.Scheduled);
    }

    [Fact]
    public void An_update_touches_only_what_changed()
    {
        _host.Render(Html.div(null, Item.Create("a"), Item.Create("b"), Html.p(new() { className = "x" }, "static")));
        var button = _host.All("button").First();
        _host.Operations.Clear();
        _host.Click("a");
        Assert.Equal(["text"], _host.Operations);
        Assert.Same(button, _host.All("button").First());
    }

    [Fact]
    public void An_unchanged_element_does_not_render_its_component_again()
    {
        var counter = Counter();
        _host.Render(Html.div(null, counter));
        _host.Render(Html.div(new() { id = "x" }, counter));
        Assert.Equal(1, _renders);
        Assert.StartsWith("<div id=\"x\">", _host.Html);
    }

    [Fact]
    public void Setting_state_while_rendering_renders_again_at_once()
    {
        _host.Render(Probe.Create(() =>
        {
            var (value, set) = State.UseState(0);
            if (value < 3) set(value + 1);
            return value;
        }));
        Assert.Equal("3", _host.Html);
        Assert.Equal(1, _host.Commits);
    }

    [Fact]
    public void Setting_the_state_of_an_unmounted_component_does_nothing()
    {
        _host.Render(Counter());
        _host.Render(null);
        _set!(1);
        Assert.Equal(0, _host.Scheduled);
    }

    [Fact]
    public void A_throwing_handler_does_not_lose_updates()
    {
        List<Exception> unhandled = [];
        _host.Root.UnhandledError += unhandled.Add;
        _host.Render(Html.div(new() { onClick = Html.onClick.Of(void () => throw new FormatException()) }, Counter()));
        Click();
        Assert.IsType<FormatException>(Assert.Single(_host.Errors));
        Assert.Equal(_host.Errors, unhandled);
        Assert.Contains("value 2", _host.Html);
    }

    private static Task Fail(MouseEvent e) => throw new FormatException();

    [Fact]
    public async Task Every_handler_shape_is_called_with_the_event()
    {
        List<string> calls = [];
        var gate = new TaskCompletionSource();
        void Group(MouseEvent e) => calls.Add($"group {e.ClientX}");
        Handler<PointerEvent>? forwarded = Html.onClick.Of(e => calls.Add($"forwarded {e.ClientX}"));
        _host.Render(Html.div(null,
            Html.button(new() { onClick = Html.onClick.Of(() => calls.Add("plain")) }),
            Html.button(new() { onClick = Html.onClick.Of(e => calls.Add($"event {e.ClientX}")) }),
            Html.button(new() { onClick = Html.onClick.Of(async () => { await gate.Task; calls.Add("async"); }) }),
            Html.button(new() { onClick = Html.onClick.Of(async e => { await gate.Task; calls.Add($"async {e.ClientX}"); }) }),
            Html.button(new() { onClick = Html.onClick.Of(Group) }),
            Html.button(new() { onClick = Html.onClick.Of(forwarded) }),
            Html.button(new() { onClick = null })));

        for (var i = 0; i < 7; i++) Click(i);
        Assert.Equal(["plain", "event 9", "group 9", "forwarded 9"], calls);
        gate.SetResult();
        for (var i = 0; i < 100 && calls.Count < 6; i++) await Task.Delay(10);
        Assert.Equal(["async", "async 9"], calls.Skip(4).Order());
    }

    [Fact]
    public async Task A_failing_async_handler_is_reported()
    {
        _host.Render(Html.div(null,
            Html.button(new() { onClick = Html.onClick.Of(async () => { await Task.Yield(); throw new FormatException(); }) }),
            Html.button(new() { onClick = Html.onClick.Of(Fail) })));
        Click(0);
        Click(1);
        for (var i = 0; i < 100 && _host.Errors.Count < 2; i++) await Task.Delay(10);
        Assert.Equal(2, _host.Errors.Count);
        Assert.All(_host.Errors, error => Assert.IsType<FormatException>(error));
    }
}
