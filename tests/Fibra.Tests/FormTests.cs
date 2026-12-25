using Fibra.Browser;

namespace Fibra.Tests;

/// <summary>Functions as a form's action (spec 5.3.1).</summary>
public class FormTests
{
    private readonly FakeHost _host = new();

    public FormTests() => Js.Runtime = new FakeRuntime();

    /// <summary>Submits the page's form, like a click on a button in it.</summary>
    private FakeObject Submit(FakeNode? button = null) => _host.Dispatch(_host.Find("form"), "submit", new() { ["submitter"] = button });

    private FakeNode Input => _host.Find("input");
    private int Resets => _host.Operations.Count(o => o == "reset");

    [Fact]
    public void The_action_gets_the_fields_and_the_form_is_reset()
    {
        FormData? data = null;
        _host.Render(Html.form(new() { action = Html.action.Of(d => { data = d; }) }, Html.input(new() { name = "a", defaultValue = "x" })));
        Assert.Equal("<form><input name=\"a\"></input></form>", _host.Html);
        _host.Type(Input, "typed");
        var native = Submit();
        Assert.Contains("preventDefault()", native.Calls);
        Assert.Equal((_host.Find("form"), null), ((FakeForm)data!.Handle).Source);
        Assert.Equal("x", Input.Value);
    }

    [Fact]
    public void Every_shape_of_action_runs()
    {
        var runs = new List<int>();
        FormAction?[] actions =
        [
            Html.action.Of(() => runs.Add(1)), Html.action.Of(_ => runs.Add(2)),
            Html.action.Of(async () => { await Task.CompletedTask; runs.Add(3); }), Html.action.Of(async _ => { await Task.CompletedTask; runs.Add(4); }),
        ];
        foreach (var action in actions)
        {
            _host.Render(Html.form(new() { action = action }));
            Submit();
            _host.Settle();
        }
        Assert.Equal([1, 2, 3, 4], runs);
        Assert.Equal(4, Resets);
    }

    [Fact]
    public async Task An_async_action_resets_the_form_when_it_is_done_and_its_state_is_shown()
    {
        var saving = new TaskCompletionSource();
        _host.Render(Probe.Create(() =>
        {
            var (name, setName) = State.UseState("Ann");
            return Html.form(new() { action = Html.action.Of(async () => { await saving.Task; setName("Bob"); }) }, Html.input(new() { defaultValue = name }));
        }));
        _host.Type(Input, "Bob");
        Submit();
        _host.Settle();
        Assert.Equal(("Bob", 0), (Input.Value, Resets));
        saving.SetResult();
        await Task.Yield();
        _host.Settle();
        // Not back to "Ann".
        Assert.Equal(("Bob", 1), (Input.Value, Resets));
    }

    [Fact]
    public void Controlled_fields_keep_showing_their_state()
    {
        _host.Render(Html.form(new() { action = Html.action.Of(() => { }) }, Html.input(new() { value = "state" }), Html.input(new() { type = "checkbox", @checked = true })));
        Submit();
        Assert.Equal(1, Resets);
        Assert.Equal("state", Input.Value);
        Assert.True(_host.All("input").Last().Checked);
    }

    [Fact]
    public void Selects_go_back_to_their_default()
    {
        Node Tree(string selected) => Html.form(new() { action = Html.action.Of(() => { }) }, Html.select(new() { defaultValue = selected }, Html.option(null, "a"), Html.option(null, "b")));
        _host.Render(Tree("b"));
        var select = _host.Find("select");
        Assert.Equal(["b"], select.Selected);
        select.Selected = ["a"];
        _host.Render(Tree("b"));
        Assert.Equal(["a"], select.Selected);
        Submit();
        Assert.Equal(["b"], select.Selected);
    }

    [Fact]
    public void A_handler_runs_first_and_can_prevent_the_action()
    {
        List<string> log = [];
        Node Tree(bool prevents) => Html.form(new()
        {
            action = Html.action.Of(() => log.Add("action")),
            onSubmit = Html.onSubmit.Of(e => { log.Add("handler"); if (prevents) e.PreventDefault(); }),
        });
        _host.Render(Tree(false));
        Submit();
        _host.Render(Tree(true));
        Submit();
        Assert.Equal(["handler", "action", "handler"], log);
        Assert.Equal(1, Resets);
    }

    [Fact]
    public void The_button_can_replace_the_action()
    {
        List<string> log = [];
        _host.Render(Html.form(new() { action = Html.action.Of(() => log.Add("form")) },
            Html.button(new() { formAction = Html.formAction.Of(() => log.Add("button")) }),
            Html.input(new() { type = "submit", formAction = Html.formAction.Of(() => log.Add("input")) }),
            Html.button(new() { formAction = "/url", title = "url" }),
            Html.button(new() { title = "plain" })));
        Submit(_host.All("button").First());
        Submit(Input);
        Submit(_host.All("button").Last());
        // The browser goes to the URL.
        Assert.Empty(Submit(_host.All("button").Single(b => b.Attributes.ContainsValue("url"))).Calls);
        Assert.Equal(["button", "input", "form"], log);
    }

    [Fact]
    public void A_button_can_have_the_only_function()
    {
        var runs = 0;
        _host.Render(Html.form(null, Html.button(new() { formAction = Html.formAction.Of(() => runs++) })));
        Submit(_host.Find("button"));
        Assert.Empty(Submit().Calls);
        Assert.Equal(1, runs);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_exception_goes_to_the_boundary(bool isAsync)
    {
        Exception Fail() => new InvalidOperationException("no");
        var action = isAsync ? Html.action.Of(async () => { await Task.CompletedTask; throw Fail(); }) : Html.action.Of((Action)(() => throw Fail()));
        _host.Render(ErrorBoundary.Create(fallback: (error, _) => Html.p(null, error.Message), onError: _ => { }, children: [Html.form(new() { action = action })]));
        Submit();
        Assert.Equal("<p>no</p>", _host.Html);
        Assert.Equal(0, Resets);
        Assert.Empty(_host.Errors);
    }

    [Fact]
    public void An_action_can_remove_its_form()
    {
        _host.Render(Probe.Create(() =>
        {
            var (isDone, setDone) = State.UseState(false);
            return isDone ? Html.p(null, "Thanks") : Html.form(new() { action = Html.action.Of(() => setDone(true)) });
        }));
        Submit();
        Assert.Equal("<p>Thanks</p>", _host.Html);
        Assert.Equal(0, Resets);
    }

    [Fact]
    public void A_function_and_a_url_replace_each_other()
    {
        var runs = 0;
        var run = Html.action.Of(() => runs++);
        Assert.Equal("<form action=\"/a\"></form>", _host.Render(Html.form(new() { action = "/a" })));
        Assert.Equal("<form></form>", _host.Render(Html.form(new() { action = run })));
        Assert.Equal("<form action=\"/b\"></form>", _host.Render(Html.form(new() { action = run, [0] = new Html.FormProps { action = "/b" } })));
        Submit();
        Assert.Equal(0, runs);
        Assert.Equal("<form></form>", _host.Render(Html.form(new() { action = "/a", [0] = new Html.FormProps { action = run }, [1] = new Html.FormProps { title = null } })));
        Submit();
        Assert.Equal(1, runs);
    }

    [Fact]
    public void Script_urls_are_still_blocked()
    {
        Assert.Equal("<form></form>", _host.Render(Html.form(new() { action = "javascript:x" })));
        Assert.Single(_host.Warnings);
    }

    [Fact]
    public void Form_data_reads_text_and_files()
    {
        FakeObject file = new() { Properties = new() { ["name"] = "a.txt", ["size"] = 3.0 } }, empty = new() { Properties = new() { ["name"] = "", ["size"] = 0.0 } };
        var data = new FormData(new FakeForm(null, null) { Fields = { ["text"] = ["a", "b"], ["file"] = [file], ["none"] = [empty] } });
        Assert.Equal(("a", null, null), (data.Get("text"), data.Get("missing"), data.Get("file")));
        Assert.Equal(["a", "b"], data.GetAll("text"));
        Assert.Equal("a.txt", data.GetFile("file")!.Name);
        Assert.Null(data.GetFile("none"));
        Assert.Null(data.GetFile("text"));
        Assert.True(data.Has("text"));
        Assert.False(data.Has("missing"));
    }

    /// <summary>The browser's FormData.</summary>
    private sealed class FakeForm(IJsObject? form, IJsObject? submitter) : IJsObject
    {
        public (IJsObject?, IJsObject?) Source => (form, submitter);
        public Dictionary<string, object[]> Fields { get; } = [];

        public Task<object?> GetAsync(string property) => throw new NotSupportedException();
        public object? Call(string method, params object?[] arguments)
        {
            var values = Fields.GetValueOrDefault((string)arguments[0]!, []);
            return method switch
            {
                "get" => values.FirstOrDefault(),
                "has" => values.Length > 0,
                "getAll" => new FakeObject { Properties = values.Index().ToDictionary(v => v.Index.ToString(), v => (object?)v.Item).Append(new("length", (double)values.Length)).ToDictionary() },
                _ => throw new NotSupportedException(method),
            };
        }

        public object? Get(string property) => throw new NotSupportedException();
        public void Set(string property, object? value) => throw new NotSupportedException();
        public Task<object?> CallAsync(string method, params object?[] arguments) => throw new NotSupportedException();
    }

    private sealed class FakeRuntime : IJsRuntime
    {
        public IJsObject CreateFormData(IJsObject form, IJsObject? submitter) => new FakeForm(form, submitter);
        public Task<byte[]> ReadBytesAsync(IJsObject blob) => throw new NotSupportedException();
        public IJsObject Global(string name) => throw new NotSupportedException();
        public Action Listen(IJsObject target, string eventType, Action<IJsObject> listener, ListenOptions options) => throw new NotSupportedException();
        public Action RequestFrame(Action<double> callback) => throw new NotSupportedException();
        public IJsObject New(string type, params object?[] arguments) => throw new NotSupportedException();
        public Action Schedule(string function, Action callback, double milliseconds) => throw new NotSupportedException();
        public IJsObject CreateObserver(string type, Action<IJsObject> callback, double threshold) => throw new NotSupportedException();
    }
}
