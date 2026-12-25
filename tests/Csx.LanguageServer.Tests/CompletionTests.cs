namespace Csx.LanguageServer.Tests;

public class CompletionTests
{
    private const string Card = "public Node Card(string title, Action? onSave = null, bool isOpen = false, Children children = default) => <p>{title}</p>;\n";

    private static async Task<List<string>> Labels(string marked, char? trigger = null) =>
        [.. (await (await TestWorkspace.CreateAsync(marked)).CompleteAsync(trigger)).Select(i => i.Label)];

    [Theory]
    [InlineData("Node A() => <$$;")]
    [InlineData("Node A() => <p><$$</p>;")]
    [InlineData("Node A() {\n  return (\n    <p>\n      <$$\n    </p>\n  );\n}")]
    [InlineData("Node A() => <di$$")]
    public async Task Tags(string source)
    {
        var labels = await Labels(Card + source, '<');
        Assert.Contains("div", labels);
        Assert.Contains("Card", labels);
        Assert.Contains("ErrorBoundary", labels);
        Assert.Contains("Fragment", labels);
        Assert.DoesNotContain("String", labels);
        Assert.DoesNotContain(labels, l => l.StartsWith("__"));
        Assert.Equal(labels.Distinct(), labels);
    }

    [Fact]
    public async Task Tags_include_variables_that_hold_a_component()
    {
        var labels = await Labels(Card + "Node A() { var Tag = Card.Component; return <$$; }");
        Assert.Contains("Tag", labels);
    }

    [Fact]
    public async Task Components_in_other_namespaces_are_offered_with_their_full_name()
    {
        var workspace = await TestWorkspace.CreateAsync(("Test.csxm", "Node A() => <$$;"), ("Lib/Button.csxm", "public Node Button() => <p/>;"), ("Lib/Hidden.csxm", "Node Hidden() => <p/>;"));
        var labels = (await workspace.CompleteAsync()).Select(i => i.Label).ToList();
        Assert.Contains("Lib.Button", labels);
        Assert.Contains("Lib", labels);
        Assert.DoesNotContain("Lib.Hidden", labels);
        Assert.Equal("Node A() => <Lib.Button;", await workspace.CompleteWithAsync("Lib.Button"));

        await workspace.ChangeAsync("Test.csxm", "Node A() => <Lib.$$;");
        Assert.Equal(["Button"], (await workspace.CompleteAsync('.')).Select(i => i.Label));
        Assert.Equal("Node A() => <Lib.Button;", await workspace.CompleteWithAsync("Button"));
    }

    [Theory]
    [InlineData("<Card $$/>")]
    [InlineData("<Card ti$$/>")]
    [InlineData("<Card $$></Card>")]
    [InlineData("<Card $$")]
    public async Task Props(string tag)
    {
        var labels = await Labels($"{Card}Node A() => {tag};");
        Assert.Equal(["children", "isOpen", "key", "onSave", "title"], labels.Order());
    }

    [Theory]
    [InlineData("title", "<Card title=\"$1\"$0/>")]
    [InlineData("isOpen", "<Card isOpen/>")]
    [InlineData("onSave", "<Card onSave={$1}$0/>")]
    public async Task Props_come_with_their_value(string prop, string expected)
    {
        var workspace = await TestWorkspace.CreateAsync(Card + "Node A() => <Card $$/>;");
        Assert.EndsWith($"Node A() => {expected};", await workspace.CompleteWithAsync(prop));
    }

    [Fact]
    public async Task Props_that_are_set_are_left_out_and_values_are_kept()
    {
        var workspace = await TestWorkspace.CreateAsync(Card + "Node A() => <Card isOpen ti$$=\"x\"/>;");
        Assert.DoesNotContain("isOpen", (await workspace.CompleteAsync()).Select(i => i.Label));
        Assert.EndsWith("<Card isOpen title=\"x\"/>;", await workspace.CompleteWithAsync("title"));
    }

    [Fact]
    public async Task Attributes_of_html_elements_and_of_rest_parameters()
    {
        var html = await Labels("Node A() => <input $$/>;", ' ');
        Assert.Contains("checked", html);
        Assert.Contains("className", html);
        Assert.Contains("onClick", html);
        Assert.Contains("ref", html);
        var rest = await Labels("Node B(int size, [Rest] Html.ButtonProps? rest) => <button {...rest}/>;\nNode A() => <B $$/>;");
        Assert.Contains("size", rest);
        Assert.Contains("disabled", rest);
        Assert.DoesNotContain("rest", rest);
    }

    [Theory]
    [InlineData("Node A(string name) => <p>{$$}</p>;", "name")]
    [InlineData("Node A(string name) => <p>{na$$}</p>;", "name")]
    [InlineData("Node A(string name) => <p>{name.$$}</p>;", "Length")]
    [InlineData("Node A(string name) => <p title={$$}/>;", "name")]
    [InlineData("Node A(string name) => <p title={name.$$}/>;", "Trim")]
    [InlineData("Node A(string name) => <input onChange={e => e.Target.$$}/>;", "Value")]
    [InlineData("Node A(string name) {\n  $$\n  return <p/>;\n}", "UseState<>")]
    [InlineData("Node A(string name) {\n  var (count, setCount) = UseState(0);\n  return <p>{co$$}</p>;\n}", "count")]
    [InlineData("Node A(Str$$ name) => <p/>;", "String")]
    [InlineData("public static class H {\n  public static int F(string text) => text.$$;\n}", "Length")]
    public async Task CSharp(string source, string expected) => Assert.Contains(expected, await Labels(source));

    [Fact]
    public async Task CSharp_replaces_the_whole_name()
    {
        var workspace = await TestWorkspace.CreateAsync("Node A(string name) => <p>{na$$m.Length}</p>;");
        Assert.Equal("Node A(string name) => <p>{name.Length}</p>;", await workspace.CompleteWithAsync("name"));
    }

    [Theory]
    [InlineData("Node A() => <p>so$$me text</p>;")]
    [InlineData("Node A() => <p title=\"so$$me\"/>;")]
    public async Task Nothing_in_text(string source) => Assert.Empty(await Labels(source));

    [Theory]
    [InlineData(' ', "Node A(int a) { return $$; }")]
    [InlineData('<', "Node A(int a) => <p>{a <$$}</p>;")]
    [InlineData('/', "Node A(int a) => <p>{a /$$}</p>;")]
    public async Task Markup_triggers_do_nothing_in_CSharp(char trigger, string source) => Assert.Empty(await Labels(source, trigger));

    [Fact]
    public async Task Close_tags()
    {
        var workspace = await TestWorkspace.CreateAsync("Node A() => <div><Lib.Box>x</$$</div>;");
        Assert.Equal(["Lib.Box"], (await workspace.CompleteAsync('/')).Select(i => i.Label));
        await workspace.ChangeAsync("Test.csxm", "Node A() => <div><Lib.Box>x</Lib.B$$></div>;");
        Assert.Equal("Node A() => <div><Lib.Box>x</Lib.Box></div>;", await workspace.CompleteWithAsync("Lib.Box"));
    }
}
