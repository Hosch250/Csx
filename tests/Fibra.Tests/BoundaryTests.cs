namespace Fibra.Tests;

/// <summary>ErrorBoundary, Suspense with lazy components, and Portal.</summary>
public class BoundaryTests
{
    private readonly FakeHost _host = new();
    private bool _fails = true;
    private Action? _reset;

    // When several components wait for the same code, .NET would continue some of them on other threads. A browser has only one.
    public BoundaryTests() => SynchronizationContext.SetSynchronizationContext(new OneThread());

    private sealed class OneThread : SynchronizationContext
    {
        public override void Post(SendOrPostCallback callback, object? state) => callback(state);
    }

    private Element Bad(string message = "bad") => Probe.Create(() => _fails ? throw new FormatException(message) : "good");

    private Element Boundary(List<Exception>? caught, params Node?[] children) => ErrorBoundary.Create(
        fallback: (error, reset) => { _reset = reset; return $"caught {error.Message}"; },
        onError: error => caught?.Add(error), children: Children.Create(children));

    [Fact]
    public void A_boundary_shows_its_fallback_until_reset()
    {
        List<Exception> caught = [];
        Assert.Equal("<div>before caught bad after</div>",
            _host.Render(Html.div(null, "before ", Boundary(caught, Html.p(null, "x", Bad())), " after")));
        Assert.Single(caught);
        Assert.Empty(_host.Errors);

        _reset!();
        Assert.Contains("caught bad", _host.Settle());
        Assert.Equal(2, caught.Count);

        _fails = false;
        _reset!();
        Assert.Equal("<div>before <p>xgood</p> after</div>", _host.Settle());
    }

    /// <summary>Like SignalR, which throws an error of its own when it's cancelled while it connects.</summary>
    private static Element Connected(int id, string text) => Probe.Create(() =>
    {
        UseEffect(async cancel =>
        {
            try { await Task.Delay(Timeout.Infinite, cancel); }
            catch (OperationCanceledException) { throw new FormatException($"connection {id} is gone"); }
        }, [id]);
        return text;
    }, key: text);

    [Fact]
    public void An_error_from_an_effect_of_the_last_page_leaves_the_new_page_alone()
    {
        List<Exception> caught = [];
        _host.Render(Boundary(caught, Connected(1, "old page")));
        _host.Settle();
        _host.Render(Boundary(caught, "new page"));
        Assert.Equal("new page", _host.Settle());
        Assert.Empty(caught);
        Assert.Equal("connection 1 is gone", Assert.Single(_host.Errors).Message);
    }

    [Fact]
    public void An_error_from_an_effect_with_old_deps_doesnt_remove_the_app()
    {
        _host.Render(Connected(1, "page"));
        _host.Settle();
        _host.Render(Connected(2, "page"));
        Assert.Equal("page", _host.Settle());
        Assert.Equal("connection 1 is gone", Assert.Single(_host.Errors).Message);

        // xUnit waits for the second connection too.
        _host.Render(null);
        _host.Settle();
    }

    [Fact]
    public void An_error_in_an_update_removes_what_was_there()
    {
        _fails = false;
        List<string> log = [];
        Setter<int>? update = null;
        var child = Probe.Create(() => { (_, update) = UseState(0); return Fragment.Create([Item.Create("item", log), Bad()]); });
        Assert.Equal("<button>item</button>good", _host.Render(Boundary(null, child)));
        _fails = true;
        update!(1);
        _host.Settle();
        // Bad itself didn't change, so only a new element makes it render.
        Assert.Equal("caught bad", _host.Html);
        Assert.Equal(["mount item", "unmount item"], log);
    }

    [Fact]
    public void An_error_in_the_fallback_goes_to_the_next_boundary()
    {
        var inner = ErrorBoundary.Create(fallback: (_, _) => Bad("inner fallback"), children: [Bad()]);
        Assert.Equal("caught inner fallback", _host.Render(Boundary(null, inner)));
    }

    [Theory]
    [InlineData("effect")]
    [InlineData("layout effect")]
    [InlineData("async effect")]
    [InlineData("cleanup")]
    public void Boundaries_catch_errors_in_effects(string where)
    {
        Setter<int>? update = null;
        void Throw() => throw new FormatException(where);
        _host.Render(Boundary(null, Probe.Create(() =>
        {
            (var n, update) = UseState(0);
            if (where == "effect") UseEffect(Throw, Deps.Once);
            if (where == "layout effect") UseLayoutEffect(Throw, Deps.Once);
#pragma warning disable CSX1004 // It ends right away.
            if (where == "async effect") UseEffect(async () => { await Task.CompletedTask; Throw(); }, Deps.Once);
#pragma warning restore CSX1004
            if (where == "cleanup") UseEffect(() => Throw, [n]);
            return "content";
        })));
        _host.Settle();
        update!(1);
        Assert.Equal("caught " + where, _host.Settle());
    }

    [Fact]
    public void Without_a_boundary_the_root_unmounts()
    {
        List<Exception> unhandled = [];
        _host.Root.UnhandledError += unhandled.Add;
        _host.Render(Html.p(null, "page"));
        Assert.Equal("", _host.Render(Html.p(null, "page", Bad())));
        Assert.IsType<FormatException>(Assert.Single(unhandled));
        Assert.Equal("<p>again</p>", _host.Render(Html.p(null, "again")));
    }

    private static int _assemblies;

    /// <summary>A lazy component whose code loads when the test says so.</summary>
    private sealed class LazyCode
    {
        private static readonly Dictionary<string, LazyCode> All = [];
        private readonly string _name = $"Lazy{Interlocked.Increment(ref _assemblies)}";
        public TaskCompletionSource Loading { get; private set; } = new();
        public int Loads { get; private set; }

        static LazyCode() => LazyAssembly.Loader = name =>
        {
            LazyCode code;
            lock (All) code = All[name];
            code.Loads++;
            return code.Loading.Task;
        };

        public LazyCode() { lock (All) All[_name] = this; }

        public Element Create(Func<Node?> body) => new LazyElement(_name, LazyAssembly.Get(_name), () => Probe.Create(body), null);
        public Task Preload() => LazyAssembly.Get(_name).LoadAsync();
        public void Retry() => Loading = new();
    }

    [Fact]
    public void Suspense_shows_its_fallback_while_code_loads()
    {
        var code = new LazyCode();
        List<string> log = [];
        Assert.Equal("<div>loading</div>", _host.Render(Html.div(null,
            Suspense.Create(fallback: "loading", children: [Item.Create("sibling", log), code.Create(() => "page")]))));
        Assert.Empty(log); // effects wait too
        code.Loading.SetResult();
        Assert.Equal("<div><button>sibling</button>page</div>", _host.Settle());
        Assert.Equal(["mount sibling"], log);
        Assert.Equal(1, code.Loads);
    }

    [Fact]
    public void Suspense_hides_content_that_was_already_there_and_keeps_its_state()
    {
        var code = new LazyCode();
        Node Tree(bool showPage) => Html.div(null, Suspense.Create(
            fallback: "loading", children: [Item.Create("sibling"), "text", showPage ? code.Create(() => "page") : null]), Html.p(null));
        _host.Render(Tree(false));
        _host.Click("sibling");
        Assert.Equal("<div>loading<p></p></div>", _host.Render(Tree(true)));
        _host.Click("sibling1"); // still there, only hidden
        code.Loading.SetResult();
        Assert.Equal("<div><button>sibling2</button>textpage<p></p></div>", _host.Settle());
    }

    /// <summary>Shows "home", or the lazy page in the same Suspense.</summary>
    private (Setter<int> SetPage, Setter<int> SetCount, TransitionStarter Start) RenderPages(Func<int, Element> page)
    {
        (Setter<int>, Setter<int>, TransitionStarter) result = default;
        _host.Render(Boundary(null, Probe.Create(() =>
        {
            var (shown, setPage) = UseState(0);
            var (count, setCount) = UseState(0);
            var (isPending, start) = UseTransition();
            result = (setPage, setCount, start);
            return Fragment.Create([isPending ? "pending " : "", $"{count} ", Suspense.Create(fallback: "loading", children: [shown == 0 ? "home" : page(shown)])]);
        })));
        return result;
    }

    [Fact]
    public void A_transition_keeps_the_old_page_until_code_has_loaded()
    {
        var code = new LazyCode();
        var (setPage, setCount, start) = RenderPages(_ => code.Create(() => "page"));
        start(() => setPage(1));
        Assert.Equal("pending 0 home", _host.Settle());
        Assert.False(_host.HasTransition);
        setCount(1);
        Assert.Equal("pending 1 home", _host.Settle());
        code.Loading.SetResult();
        Assert.Equal("1 page", _host.Settle());
        Assert.Equal(1, code.Loads);
    }

    [Fact]
    public void A_transition_shows_the_fallback_of_a_new_suspense()
    {
        var code = new LazyCode();
        var (setPage, _, start) = RenderPages(_ => Suspense.Create(fallback: "inner", children: [code.Create(() => "page")]));
        start(() => setPage(1));
        Assert.Equal("0 inner", _host.Settle());
        code.Loading.SetResult();
        Assert.Equal("0 page", _host.Settle());
    }

    [Fact]
    public void Leaving_a_page_that_still_loads_ends_the_transition()
    {
        var code = new LazyCode();
        var (setPage, _, start) = RenderPages(_ => code.Create(() => "page"));
        start(() => setPage(1));
        _host.Settle();
        start(() => setPage(0));
        Assert.Equal("0 home", _host.Settle());
        code.Loading.SetResult();
        Assert.Equal("0 home", _host.Settle());
    }

    [Fact]
    public void Code_that_fails_in_a_transition_goes_to_the_boundary_after_one_try()
    {
        var code = new LazyCode();
        var (setPage, _, start) = RenderPages(_ => code.Create(() => "page"));
        start(() => setPage(1));
        _host.Settle();
        code.Loading.SetException(new IOException("offline"));
        Assert.Equal("caught offline", _host.Settle());
        Assert.Equal(1, code.Loads);
    }

    [Fact]
    public void An_urgent_update_to_lazy_content_still_shows_the_fallback()
    {
        var code = new LazyCode();
        var (setPage, _, start) = RenderPages(_ => code.Create(() => "page"));
        start(() => setPage(1));
        _host.Settle();
        setPage(2);
        Assert.Equal("0 loading", _host.Settle());
        code.Loading.SetResult();
        Assert.Equal("0 page", _host.Settle());
    }

    [Fact]
    public void Preloaded_code_renders_without_a_fallback()
    {
        var code = new LazyCode();
        code.Preload();
        code.Loading.SetResult();
        Assert.Equal("page", _host.Render(Suspense.Create(fallback: "loading", children: [code.Create(() => "page")])));
        Assert.Equal(1, code.Loads);
    }

    [Fact]
    public void Failed_code_goes_to_the_boundary_and_reset_loads_it_again()
    {
        var code = new LazyCode();
        _host.Render(Boundary(null, Suspense.Create(fallback: "loading", children: [code.Create(() => "page")])));
        code.Loading.SetException(new IOException("offline"));
        Assert.Equal("caught offline", _host.Settle());
        code.Retry();
        _reset!();
        Assert.Equal("loading", _host.Settle());
        code.Loading.SetResult();
        Assert.Equal("page", _host.Settle());
        Assert.Equal(2, code.Loads);
    }

    [Fact]
    public void Without_suspense_the_page_waits()
    {
        var code = new LazyCode();
        _host.Render("old");
        Assert.Equal("old", _host.Render(code.Create(() => "page")));
        Assert.Contains("without a <Suspense>", Assert.Single(_host.Warnings));
        code.Loading.SetResult();
        Assert.Equal("page", _host.Settle());
    }

    /// <summary>In development, an app that publishing splits has all its code from the start.</summary>
    [Fact]
    public void Without_suspense_there_is_a_warning_even_if_the_code_is_there()
    {
        var code = new LazyCode();
        code.Preload();
        code.Loading.SetResult();
        Assert.Equal("page", _host.Render(code.Create(() => "page")));
        Assert.Contains("without a <Suspense>", Assert.Single(_host.Warnings));
    }

    [Fact]
    public void Lazy_code_in_a_fallback_waits_at_the_outer_suspense()
    {
        LazyCode page = new(), spinner = new();
        _host.Render(Suspense.Create(fallback: "outer", children:
            [Suspense.Create(fallback: spinner.Create(() => "spinner"), children: [page.Create(() => "page")])]));
        Assert.Equal("outer", _host.Html);
        spinner.Loading.SetResult();
        Assert.Equal("spinner", _host.Settle());
        page.Loading.SetResult();
        Assert.Equal("page", _host.Settle());
    }

    [Fact]
    public void A_portal_renders_elsewhere_and_its_events_follow_the_component_tree()
    {
        List<string> log = [];
        var body = new FakeNode { Tag = "body" };
        var target = new Browser.DomElement(body);
        Node Tree(bool isOpen) => Html.div(new() { onClick = Html.onClick.Of(() => log.Add("around")) },
            isOpen ? Portal.Create(target, [Html.button(new() { onClick = Html.onClick.Of(() => log.Add("inside")) }, "ok")]) : null,
            Html.p(null));
        _host.Render(Tree(false));
        Assert.Equal("<div><p></p></div>", _host.Render(Tree(true)));
        Assert.Equal("<body><button>ok</button></body>", body.Html);
        Assert.True(_host.IsListening(body, "click"));
        _host.Click("ok");
        Assert.Equal(["inside", "around"], log);
        _host.Render(Tree(false));
        Assert.Equal("<body></body>", body.Html);
    }
}
