using Csx.Tests.Components;

namespace Csx.Tests;

/// <summary>Renders the components in Components.csxm.</summary>
public class ComponentTests
{
    private readonly FakeHost _host = new();
    private readonly Root _root;

    public ComponentTests() => _root = new(_host);

    private string Render(Node? node)
    {
        _root.Render(node);
        return _host.Html;
    }

    [Fact]
    public void Counter_counts()
    {
        Assert.Contains("Current count: 0", Render(Counter.Create()));
        _root.Dispatch([1], new MouseEvent());
        Assert.Contains("Current count: 1", _host.Html);
        _root.Dispatch([4], new MouseEvent()); // the second button, after one more render
        Assert.Contains("Current count: 3", _host.Html);
    }

    [Fact]
    public void Defaults_apply_inside_the_component()
    {
        Assert.Equal("<section>Ann (18)</section>", Render(Greeting.Create(name: "Ann")));
        Assert.Equal("<section>Dr. Ann (0)!</section>", Render(Greeting.Create(name: "Ann", age: 0, title: "Dr. ", children: ["!"])));
        Assert.Equal(18, new Greeting.Props { name = "Ann" }.age);
        Assert.NotEqual(new Greeting.Props { name = "Ann" }, new Greeting.Props { name = "Bob" });
    }

    [Fact]
    public void Generic_components_infer_their_type_arguments() =>
        Assert.Equal("<ul><li>a</li><li>b</li></ul>", Render(Orders.Create(orders: [new(1, "a"), new(2, "b")])));

    [Fact]
    public void Rest_and_spread_follow_source_order()
    {
        var saved = 0;
        var html = Render(Page.Create(onSave: () => saved++));
        Assert.Equal(
            """<button class="big" title="mine" type="submit" aria-label="Save" data-n="5" id="fixed">Save</button><section>Ann (30)</section>end""",
            html);
        _root.Dispatch([1], new MouseEvent());
        Assert.Equal(1, saved);
    }
}
