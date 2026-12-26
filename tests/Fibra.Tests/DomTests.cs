using Fibra.Browser;

namespace Fibra.Tests;

/// <summary>Attributes, refs, events and form controls.</summary>
public class DomTests
{
    private readonly FakeHost _host = new();

    [Fact]
    public void Attributes_follow_react()
    {
        Assert.Equal(
            """<label for="x" tabindex="0" draggable="false" class="c" aria-hidden="true" data-n="1.5">t</label>""",
            _host.Render(Html.label(new() { htmlFor = "x", tabIndex = 0, draggable = false, className = "c", hidden = false, ["aria-hidden"] = true, ["data-n"] = 1.5 }, "t")));
        Assert.Equal("""<a download="" href="/a">t</a>""", _host.Render(Html.a(new() { download = true, href = "/a" }, "t")));
        Assert.Equal("""<td colspan="2" width="50%"></td>""", _host.Render(Html.td(new() { colSpan = 2, width = "50%" })));
    }

    [Fact]
    public void Updates_set_and_remove_only_what_changed()
    {
        _host.Render(Html.a(new() { href = "/a", title = "t", style = new() { color = "red", marginTop = 8, opacity = 0.5, ["--gap"] = 3 } }));
        Assert.Equal("""<a href="/a" title="t" style="color: red; margin-top: 8px; opacity: 0.5; --gap: 3"></a>""", _host.Html);
        _host.Operations.Clear();
        Assert.Equal("""<a href="/b" style="margin-top: 0"></a>""", _host.Render(Html.a(new() { href = "/b", style = new() { marginTop = 0 } })));
        Assert.Equal(2, _host.Operations.Count);
    }

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData(" java\nscript:alert(1)")]
    [InlineData("\u0001JAVASCRIPT:x")]
    public void Script_urls_are_blocked(string url)
    {
        _host.Render(Html.a(new() { href = "/ok" }));
        Assert.Equal("<a></a>", _host.Render(Html.a(new() { href = url })));
        Assert.Contains("blocked", Assert.Single(_host.Warnings));
        Assert.Equal("""<a href="/javascript:x"></a>""", _host.Render(Html.a(new() { href = "/javascript:x" })));
    }

    [Fact]
    public void Svg_elements_get_their_namespace()
    {
        _host.Render(Html.div(null, Html.svg(new() { viewBox = "0 0 1 1", strokeWidth = 2 }, Html.a(null), Html.foreignObject(null, Html.p(null)))));
        Assert.Contains("""<svg viewBox="0 0 1 1" stroke-width="2">""", _host.Html);
        Assert.Equal([false, true, true, true, false], new[] { "div", "svg", "a", "foreignObject", "p" }.Select(tag => _host.Find(tag).IsSvg));
    }

    [Fact]
    public void Raw_html_replaces_the_children()
    {
        Assert.Equal("<p><b>x</b></p>", _host.Render(Html.p(new() { dangerouslySetInnerHTML = new() { __html = "<b>x</b>" } })));
    }

    [Fact]
    public void Refs_are_set_before_layout_effects_and_cleared_on_unmount()
    {
        var input = new Ref<HtmlInputElement>();
        var any = new Ref<HtmlElement>();
        var wasSet = false;
        _host.Render(Probe.Create(() =>
        {
            State.UseLayoutEffect(() => { wasSet = input.Current is not null; input.Current?.Focus(); }, Deps.Once);
            return Html.div(new() { @ref = null }, Html.input(new() { @ref = input }), Html.input(new() { @ref = any }));
        }));
        Assert.True(wasSet);
        Assert.Equal(["focus()"], _host.Find("input").Calls);
        Assert.NotEqual<DomElement>(input.Current!, any.Current!);
        _host.Render(null);
        Assert.Null(input.Current);
        Assert.Null(any.Current);
    }

    [Fact]
    public void Events_go_down_and_then_up_until_stopped()
    {
        List<string> log = [];
        Handler<PointerEvent>? Log(string name) => Html.onClick.Of(e => log.Add($"{name} {e.CurrentTarget!.Handle.Get("name")}"));
        _host.Render(Html.div(new() { onClick = Log("up div"), onClickCapture = Log("down div") },
            Html.p(new() { onClick = Html.onClick.Of(e => { log.Add("up p"); e.StopPropagation(); e.PreventDefault(); }), onClickCapture = Log("down p") },
                Html.button(new() { onClick = Log("up button") }))));
        var native = _host.Dispatch(_host.Find("button"), "click");
        Assert.Equal(["down div ", "down p ", "up button ", "up p"], log);
        Assert.Equal(["stopPropagation()", "preventDefault()"], native.Calls);
    }

    [Fact]
    public void Enter_and_leave_skip_the_common_ancestors()
    {
        List<string> log = [];
        Html.HtmlProps Props(string name) => new()
        {
            onMouseEnter = Html.onMouseEnter.Of(() => log.Add("enter " + name)),
            onMouseLeave = Html.onMouseLeave.Of(() => log.Add("leave " + name)),
        };
        _host.Render(Html.section(Props("section"), Html.nav(Props("nav"), Html.b(Props("b"))), Html.i(Props("i"))));
        _host.MoveMouse(null, _host.Find("b"));
        _host.MoveMouse(_host.Find("b"), _host.Find("i"));
        _host.MoveMouse(_host.Find("i"), null);
        Assert.Equal(["enter section", "enter nav", "enter b", "leave b", "leave nav", "enter i", "leave i", "leave section"], log);
    }

    [Fact]
    public void Disabled_buttons_ignore_the_mouse()
    {
        var clicks = 0;
        _host.Render(Html.button(new() { disabled = true, onClick = Html.onClick.Of(() => clicks++) }, "x"));
        _host.Click("x");
        Assert.Equal(0, clicks);
    }

    private Element TextBox(Func<string, string> accept) => Probe.Create(() =>
    {
        var (text, setText) = State.UseState("");
        return Html.input(new() { value = text, onChange = Html.inputOnChange.Of(e => setText(accept(e.Target.Value))) });
    });

    [Fact]
    public void A_controlled_input_shows_only_what_its_state_says()
    {
        _host.Render(TextBox(text => text.ToUpperInvariant()));
        var input = _host.Find("input");
        _host.Type(input, "abc");
        Assert.Equal("ABC", input.Value);
        _host.Render(TextBox(_ => "ABC"));
        _host.Type(input, "ABCd");
        Assert.Equal("ABC", input.Value);
    }

    [Fact]
    public void A_controlled_input_without_onChange_is_read_only()
    {
        _host.Render(Html.input(new() { value = 5 }));
        _host.Type(_host.Find("input"), "6");
        Assert.Equal("5", _host.Find("input").Value);
    }

    [Fact]
    public void An_uncontrolled_input_keeps_what_was_typed()
    {
        _host.Render(Html.input(new() { defaultValue = "a" }));
        var input = _host.Find("input");
        Assert.Equal("a", input.Get("defaultValue"));
        _host.Type(input, "b");
        _host.Render(Html.input(new() { defaultValue = "c", title = "new" }));
        Assert.Equal("b", input.Value);
    }

    [Fact]
    public void Radio_buttons_of_a_group_are_restored_together()
    {
        Element Radio(bool isOn) => Html.input(new() { type = "radio", name = "g", @checked = isOn });
        _host.Render(Html.div(null, Radio(true), Radio(false)));
        var (first, second) = (_host.All("input").First(), _host.All("input").Last());
        (first.Checked, second.Checked) = (false, true); // as the browser does on a click
        _host.Dispatch(second, "change");
        Assert.Equal((true, false), (first.Checked, second.Checked));
    }

    [Fact]
    public void A_select_is_set_after_its_options()
    {
        Node Tree(params string[] options) => Html.select(new() { value = "b" }, Html.Child(options.Select(o => Html.option(new() { key = o, value = o }))));
        _host.Render(Tree("a", "b"));
        Assert.Equal(["b"], _host.Find("select").Selected);
        _host.Render(Html.select(new() { multiple = true, value = new[] { "a", "c" } }));
        Assert.Equal(["a", "c"], _host.Find("select").Selected);
    }

    [Fact]
    public void Autofocus_happens_once_on_mount()
    {
        _host.Render(Html.input(new() { autoFocus = true }));
        _host.Render(Html.input(new() { autoFocus = true, title = "x" }));
        Assert.Single(_host.Operations, "focus");
    }

    [Fact]
    public void Updates_in_a_list_skip_the_unchanged_siblings_around_them()
    {
        var host = new FakeHost();
        var setters = new Setter<int>[7];
        List<int> rendered = [];
        Element Row(int i) => Probe.Create(() =>
        {
            rendered.Add(i);
            var (count, setCount) = State.UseState(0);
            setters[i] = setCount;
            return Html.li(null, $"{i}:{count}");
        }, key: i);
        host.Render(Html.ul(null, Html.Child(Enumerable.Range(0, 7).Select(Row))));

        // The first, one between others, two in a row, and the last.
        foreach (var changed in new int[][] { [0], [3], [2, 3], [1, 5], [6], [0, 6] })
        {
            rendered.Clear();
            host.Operations.Clear();
            foreach (var i in changed) setters[i](10 + i + host.Commits * 100);
            host.Settle();
            Assert.Equal(changed, rendered);
            Assert.Equal(changed.Select(_ => "text"), host.Operations);
        }
    }
}
