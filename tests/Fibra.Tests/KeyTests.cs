namespace Fibra.Tests;

/// <summary>Ports of React's ReactMultiChild, ReactMultiChildReconcile, ReactMultiChildText and ReactIdentity tests.</summary>
public class KeyTests
{
    private readonly FakeHost _host = new();
    private readonly List<string> _log = [];

    /// <summary>Renders one keyed Item per letter. A "-" is a child that renders nothing.</summary>
    private string Render(string letters)
    {
        var html = _host.Render(Html.div(null, Html.Child(letters.Select(c => c == '-' ? null : Item.Create(c.ToString(), _log, key: c)))));
        return html.Replace("<div>", "").Replace("</div>", "").Replace("<button>", "").Replace("</button>", " ").Trim();
    }

    private static string Spaced(string letters) => string.Join(" ", letters.Replace("-", "").AsEnumerable());

    [Theory]
    [InlineData("a", "b")]
    [InlineData("ab", "ba")]
    [InlineData("abcd", "dcba")]
    [InlineData("abcd", "bcda")]
    [InlineData("abcd", "dabc")]
    [InlineData("ab-cd", "-dc-ba")]
    [InlineData("abc", "xaybzc")]
    [InlineData("xaybzc", "abc")]
    [InlineData("abcd", "")]
    [InlineData("", "abcd")]
    [InlineData("-a-b", "ab--")]
    [InlineData("abcde", "eXcYa")]
    public void Children_with_keys_keep_their_state_and_their_node(string before, string after)
    {
        Render(before);
        foreach (var letter in before.Replace("-", "")) _host.Click(letter.ToString());
        var nodes = _host.All("button").ToDictionary(node => node.InnerText);
        _log.Clear();

        var kept = before.Intersect(after).Where(c => c != '-').ToArray();
        Assert.Equal(string.Join(" ", after.Replace("-", "").Select(c => kept.Contains(c) ? $"{c}1" : $"{c}")), Render(after));
        Assert.All(kept, c => Assert.Same(nodes[$"{c}1"], _host.All("button").Single(node => node.InnerText == $"{c}1")));

        var mounted = after.Except(before).Where(c => c != '-').Select(c => $"mount {c}");
        var unmounted = before.Except(after).Where(c => c != '-').Select(c => $"unmount {c}");
        Assert.Equal(unmounted.Concat(mounted).Order(), _log.Order());
    }

    [Fact]
    public void Any_order_can_become_any_other()
    {
        var random = new Random(1);
        for (var i = 0; i < 500; i++)
        {
            var letters = random.GetItems("abcdefghij--".AsSpan(), random.Next(12)).Distinct().Append('-').ToArray();
            random.Shuffle(letters);
            Assert.Equal(Spaced(new(letters)), Render(new(letters)));
        }
        // The container, the div, and each button with its text: nothing is leaked.
        Assert.Equal(2 + 2 * _host.All("button").Count(), _host.NodeCount);
    }

    [Theory]
    [InlineData("abcde", "bcdea", 1)]
    [InlineData("abcde", "abced", 1)]
    [InlineData("abcde", "abcde", 0)]
    [InlineData("abcde", "acde", 0)]
    [InlineData("abcde", "eabcd", 4)] // React's algorithm also moves the four here.
    public void Only_children_out_of_order_move(string before, string after, int moves)
    {
        Render(before);
        _host.Operations.Clear();
        Render(after);
        Assert.Equal(moves, _host.Operations.Count(o => o == "move"));
        Assert.DoesNotContain("create", _host.Operations);
    }

    [Fact]
    public void Children_without_keys_match_by_position()
    {
        Node Tree(bool withFirst) => Html.div(null, withFirst ? Item.Create("first") : null, Item.Create("second"));
        _host.Render(Tree(true));
        _host.Click("second");
        Assert.Equal("<div><button>second1</button></div>", _host.Render(Tree(false)));
        Assert.Equal("<div><button>first</button><button>second1</button></div>", _host.Render(Tree(true)));
    }

    [Fact]
    public void Another_type_or_key_replaces_the_child()
    {
        _host.Render(Html.div(null, Item.Create("a", key: 1)));
        _host.Click("a");
        Assert.Equal("<div><button>a</button></div>", _host.Render(Html.div(null, Item.Create("a", key: 2))));
        Assert.Equal("<div><p>a</p></div>", _host.Render(Html.div(null, Html.p(new() { key = 2 }, "a"))));
    }

    [Fact]
    public void State_is_not_shared_between_lists_or_levels()
    {
        Node Tree(bool swap)
        {
            Node?[] one = [Item.Create("x", key: "k")], two = [Item.Create("y", key: "k")];
            return Html.div(null, Html.Child(swap ? two : one), Html.Child(swap ? one : two));
        }
        _host.Render(Tree(false));
        _host.Click("x");
        // The lists are matched by position, so the state stays with the first list.
        Assert.Equal("<div><button>y1</button><button>x</button></div>", _host.Render(Tree(true)));
    }

    [Fact]
    public void Moving_a_component_moves_all_its_nodes()
    {
        Element Pair(string name) => Probe.Create(() => Fragment.Create([Html.p(null, name + 1), Html.p(null, name + 2)]), key: name);
        Node Tree(params string[] names) => Html.div(null, Html.Child(names.Select(Pair)), Html.span(null));
        _host.Render(Tree("a", "b", "c"));
        Assert.Equal("<div><p>c1</p><p>c2</p><p>a1</p><p>a2</p><p>b1</p><p>b2</p><span></span></div>", _host.Render(Tree("c", "a", "b")));
    }

    [Fact]
    public void Text_and_elements_can_replace_each_other()
    {
        Node?[] values = ["text", 5, null, "", Html.p(null, "p"), new Node?[] { "a", 1, null }];
        foreach (var first in values)
            foreach (var second in values)
            {
                var fresh = new FakeHost().Render(Html.div(null, second, "|", first));
                _host.Render(Html.div(null, first, "|", second));
                Assert.Equal(fresh, _host.Render(Html.div(null, second, "|", first)));
            }
    }

    [Fact]
    public void Duplicate_keys_are_reported()
    {
        _host.Render(Html.div(null, Item.Create("a", key: 1), Item.Create("b", key: 1)));
        Assert.Contains("same key, \"1\"", Assert.Single(_host.Warnings));
    }

    private static Element Row(string text) => Html.li(null, text);

    [Fact]
    public void A_list_without_keys_is_reported_once()
    {
        Element List(params string[] items) => Probe.Create(() => Fragment.Create([Html.Child(items.Select(Row))]));
        _host.Render(Html.div(null, List("a", "b"), List("c")));
        _host.Render(Html.div(null, List("a", "b", "c"), List("c")));
        Assert.Contains("A list in <Probe> has a <li> without a key", Assert.Single(_host.Warnings));

        _host.Render(Probe.Create(() => Html.Child(new[] { Item.Create("a", key: 1), Item.Create("b") })));
        Assert.Contains("has a <Item> without a key", _host.Warnings.Last());
        Assert.Equal(2, _host.Warnings.Count);
    }

    [Fact]
    public void Content_that_needs_no_keys_is_not_reported()
    {
        Children children = [Row("a"), Row("b")];
        _host.Render(Html.div(null,
            Row("c"),
            Html.Child(children),
            Fragment.Create(children),
            Html.Child(new[] { "d", "e" }.Select(text => (Node)text)),
            Html.Child(new Node?[] { null, Html.li(new() { key = 1 }) }),
            Html.Child(Array.Empty<Element>())));
        Assert.Empty(_host.Warnings);
    }

    [Fact]
    public void Unmounting_cleans_up_everything()
    {
        Render("abc");
        _host.Root.Unmount();
        Assert.Equal("", _host.Html);
        Assert.Equal(1, _host.NodeCount);
        Assert.Equal(3, _log.Count(entry => entry.StartsWith("unmount")));
    }
}
