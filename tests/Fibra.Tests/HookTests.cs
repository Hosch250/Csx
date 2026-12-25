using static Fibra.State;

namespace Fibra.Tests;

public class HookTests
{
    private readonly FakeHost _host = new();

    [Fact]
    public void State_can_start_from_a_function_a_value_or_null()
    {
        var calls = 0;
        Setter<int>? set = null;
        _host.Render(Probe.Create(() =>
        {
            (var lazy, set) = UseState(() => { calls++; return 5; });
            var (text, _) = UseState<string?>(null);
            var (list, _) = UseState(() => new List<int> { 1, 2 });
            return $"{lazy} {text ?? "null"} {list.Count}";
        }));
        Assert.Equal("5 null 2", _host.Html);
        set!(6);
        Assert.Equal("6 null 2", _host.Settle());
        Assert.Equal(1, calls);
    }

    [Fact]
    public void Reducers_use_the_latest_state()
    {
        Action<int>? add = null;
        _host.Render(Probe.Create(() => { (var sum, add) = UseReducer((int state, int n) => state + n, 10); return sum; }));
        add!(1);
        add(2);
        Assert.Equal("13", _host.Settle());
    }

    [Fact]
    public void Memo_and_callback_change_only_with_their_deps()
    {
        List<(object, Func<int>)> seen = [];
        Node Tree(int id) => Probe.Create(() =>
        {
            seen.Add((UseMemo(() => new object(), [id]), UseCallback(() => id, [id])));
            return null;
        });
        _host.Render(Tree(1));
        _host.Render(Tree(1));
        _host.Render(Tree(2));
        Assert.Equal(seen[0], seen[1]);
        Assert.NotEqual(seen[1].Item1, seen[2].Item1);
        Assert.Equal(2, seen[2].Item2());
    }

    [Fact]
    public void Refs_and_ids_stay_the_same()
    {
        List<(Ref<int> Ref, string Id)> seen = [];
        Element Tree() => Probe.Create(() =>
        {
            var renders = UseRef(0);
            renders.Current++;
            seen.Add((renders, UseId()));
            return seen[^1].Id;
        });
        _host.Render(Tree());
        _host.Render(Tree());
        Assert.Equal(seen[0], seen[1]);
        Assert.Equal(2, seen[0].Ref.Current);
        _host.Render(Html.div(null, Tree(), Tree()));
        Assert.Equal(3, seen.Select(s => s.Id).Distinct().Count());
    }

    [Fact]
    public void An_external_store_is_followed_until_unmount()
    {
        var value = 1;
        Action? changed = null;
        Func<Action, Action> subscribe = callback => { changed += callback; return () => changed -= callback; };
        _host.Render(Probe.Create(() => UseSyncExternalStore(subscribe, () => value)));
        value = 2; // before the subscription exists
        Assert.Equal("2", _host.Settle());
        value = 3;
        changed!();
        Assert.Equal("3", _host.Settle());
        _host.Render(null);
        _host.Settle();
        Assert.Null(changed);
    }

    [Fact]
    public void Changing_the_order_of_hooks_is_an_error()
    {
        Setter<bool>? set = null;
        _host.Render(Probe.Create(() =>
        {
            (var more, set) = UseState(false);
            if (more) UseState(1);
            return null;
        }));
        set!(true);
        _host.Settle();
        Assert.Contains("same order", Assert.Single(_host.Errors).Message);
    }

    [Memo]
    private sealed class Label : IComponent<Label.Props>
    {
        public static int Renders;
        public sealed record Props(string Text, Children Children) : PropsBase;
        public static Node? Render(Props props)
        {
            Renders++;
            return Fragment.Create([props.Text, props.Children, ThemeContext.Use()]);
        }
        public static Element Create(string text, params ReadOnlySpan<Node?> children) =>
            new ComponentElement<Label, Props>(new(text, Children.Create(children)), null);
    }

    private abstract class ThemeContext : Context<string>
    {
        public static string Use() => Context.Read(typeof(ThemeContext), () => "default");
        public static Element Create(string value, params ReadOnlySpan<Node?> children) =>
            new ContextElement<string>(typeof(ThemeContext), value, Children.Create(children), null);
    }

    [Fact]
    public void Memo_components_render_only_for_other_props_or_contexts()
    {
        Label.Renders = 0;
        Node Tree(string theme, string text) => ThemeContext.Create(theme, Html.p(null, Label.Create(text, "child")));
        Assert.Equal("<p>achildlight</p>", _host.Render(Tree("light", "a")));
        _host.Render(Tree("light", "a"));
        Assert.Equal(1, Label.Renders);
        Assert.Equal("<p>bchildlight</p>", _host.Render(Tree("light", "b")));
        Assert.Equal("<p>bchilddark</p>", _host.Render(Tree("dark", "b")));
        Assert.Equal(3, Label.Renders);
    }

    [Fact]
    public void Contexts_give_the_nearest_value_or_the_default()
    {
        Element Reader() => Probe.Create(() => ThemeContext.Use());
        Assert.Equal("<div>default,a,b,a</div>", _host.Render(Html.div(null,
            Reader(), ",", ThemeContext.Create("a", Reader(), ",", ThemeContext.Create("b", Reader()), ",", Reader()))));
    }

    [Fact]
    public void A_comparer_decides_what_a_change_is()
    {
        var renders = 0;
        Setter<int[]> set = null!;
        var sameContent = EqualityComparer<int[]>.Create((a, b) => a!.SequenceEqual(b!));
        _host.Render(Probe.Create(() => { renders++; (var list, set) = UseState([1, 2], sameContent); return list.Length; }));
        set([1, 2]);
        _host.Settle();
        Assert.Equal(1, renders);
        set([1, 2, 3]);
        _host.Settle();
        Assert.Equal(("3", 2), (_host.Html, renders));
    }

    [Fact]
    public void AlwaysChanged_renders_changes_in_place()
    {
        Setter<List<int>> set = null!;
        Action<int> add = null!;
        var always = StateComparer.AlwaysChanged<List<int>>();
        _host.Render(Probe.Create(() =>
        {
            (var list, set) = UseState([], always);
            (var added, add) = UseReducer((List<int> all, int n) => { all.Add(n); return all; }, [], always);
            return $"{list.Count} {added.Count}";
        }));
        set.Update(list => { list.Add(1); return list; });
        Assert.Equal("1 0", _host.Settle());
        add(5);
        Assert.Equal("1 1", _host.Settle());
    }

    [Fact]
    public void The_comparer_of_the_latest_render_is_used()
    {
        Setter<int> set = null!;
        Node Tree(int step) => Probe.Create(() =>
        {
            (var n, set) = UseState(0, EqualityComparer<int>.Create((a, b) => Math.Abs(a - b) < step));
            return n;
        });
        _host.Render(Tree(10));
        set(5);
        Assert.Equal("0", _host.Settle());
        _host.Render(Tree(2));
        set(5);
        Assert.Equal("5", _host.Settle());
    }
}
