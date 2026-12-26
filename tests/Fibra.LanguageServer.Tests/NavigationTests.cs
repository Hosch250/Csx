using Fibra.LanguageServer.Features;
using Fibra.LanguageServer.Protocol;

namespace Fibra.LanguageServer.Tests;

public class NavigationTests
{
    /// <summary>The marks are where the declaration is.</summary>
    private static async Task ExpectDefinition(params (string, string)[] files)
    {
        var workspace = await TestWorkspace.CreateAsync(files);
        var symbol = await SymbolFinding.FindAsync(workspace.Snapshot, workspace.File, workspace.Caret, default);
        workspace.ExpectMarked((await SymbolFinding.DeclarationsAsync(workspace.Snapshot, symbol!, default)).Select(d => (d.Path, d.Span)));
    }

    /// <summary>The marks are every use, without the declaration.</summary>
    private static async Task ExpectReferences(params (string, string)[] files)
    {
        var workspace = await TestWorkspace.CreateAsync(files);
        var symbol = await SymbolFinding.FindAsync(workspace.Snapshot, workspace.File, workspace.Caret, default);
        workspace.ExpectMarked((await SymbolFinding.ReferencesAsync(workspace.Snapshot, symbol!, default)).Select(d => (d.Path, d.Span)));
    }

    [Theory]
    [InlineData("Node [|Card|](string title) => <p>{title}</p>;\nNode A() => <Ca$$rd title=\"x\"/>;")]
    [InlineData("Node [|Card|](string title) => <p>{title}</p>;\nNode A() => <Card$$ title=\"x\"/>;")]
    [InlineData("Node [|Card|](Children children) => <p>{children}</p>;\nNode A() => <Card>x</Ca$$rd>;")]
    [InlineData("Node Card(string [|title|]) => <p>{title}</p>;\nNode A() => <Card ti$$tle=\"x\"/>;")]
    [InlineData("Node Card(int [|size|] = 5) => <p>{size}</p>;\nNode A() => <Card si$$ze={3}/>;")]
    [InlineData("Node Card(string [|title|]) => <p>{ti$$tle}</p>;")]
    [InlineData("Node A() {\n  var ([|count|], setCount) = UseState(0);\n  return <p>{count$$}</p>;\n}")]
    [InlineData("Node A() {\n  var (count, [|setCount|]) = UseState(0);\n  return <button onClick={() => set$$Count(c => c + 1)}/>;\n}")]
    [InlineData("Node [|Table|]<T>(T item) => <p/>;\nNode A() => <Ta$$ble item={5}/>;")]
    public Task Definition(string source) => ExpectDefinition(("Test.csxm", source));

    [Fact]
    public Task Definition_in_another_file() => ExpectDefinition(
        ("Test.csxm", "Node A() => <Ca$$rd/>;"), ("Card.csxm", "/// <summary>A card.</summary>\nNode [|Card|]() => <p/>;"));

    [Fact]
    public Task Definition_in_another_project() => ExpectDefinition(
        ("Test.csxm", "Node A() => <Lib.Ca$$rd/>;"), ("Lib/Card.csxm", "public Node [|Card|]() => <p/>;"));

    [Fact]
    public async Task Definition_of_a_lazy_component_and_its_props()
    {
        await ExpectDefinition(("Test.csxm", "Node A() => <Lib.Pa$$ge id={1}/>;"), ("Lib/Page.csxm", "[Lazy] public Node [|Page|](int id) => <p/>;"));
        await ExpectDefinition(("Test.csxm", "Node A() => <Lib.Page i$$d={1}/>;"), ("Lib/Page.csxm", "[Lazy] public Node Page(int [|id|]) => <p/>;"));
    }

    [Fact]
    public Task References_of_a_component() => ExpectReferences(
        ("Test.csxm", "Node Ca$$rd(Children children) => <p/>;\nNode A() => <><[|Card|]>x</Card><[|Card|]/></>;"),
        ("Other.csxm", "Node B() => <[|Card|]/>;"));

    [Fact]
    public Task References_of_a_method_in_a_class() => ExpectReferences(
        ("Test.csxm", "Node A() => <p>{Texts.[|Hel$$lo|]()}{Texts.[|Hello|]()}</p>;"),
        ("Texts.cs", "public class Texts { public static string Hello() => \"\"; }"));

    [Fact]
    public Task References_of_a_prop() => ExpectReferences(
        ("Test.csxm", "Node Card(string ti$$tle, int size = 1) => <p title={[|title|]}>{[|title|]}</p>;"),
        ("Other.csxm", "Node B() => <Card [|title|]=\"x\"/>;\nNode C(Card.Props p) => <Card {...p} [|title|]=\"y\"/>;"));

    [Theory]
    [InlineData("Node A() => <[|d$$iv|]><div/></[|div|]>;")]
    [InlineData("Node [|B|](Children children) => <p/>;\nNode A() => <[|B|]>x</[|B|]$$>;")]
    [InlineData("Node A(int [|n|]) => <p>{[|n|]$$ + [|n|]}</p>;")]
    public async Task Highlight(string source)
    {
        var workspace = await TestWorkspace.CreateAsync(source);
        var spans = await Highlights.GetAsync(workspace.Snapshot, workspace.File, workspace.Caret, default);
        workspace.ExpectMarked(spans.Select(span => (workspace.File.Path, span)));
    }

    private static async Task<Hover?> HoverAt(params (string, string)[] files)
    {
        var workspace = await TestWorkspace.CreateAsync(files);
        return await HoverText.GetAsync(workspace.Snapshot, workspace.File, workspace.Caret, default);
    }

    [Theory]
    [InlineData("/// <summary>A card.</summary>\nNode Card(string title, int size = 5) => <p/>;\nNode A() => <Ca$$rd title=\"x\"/>;", "Node Card(string title, int size)", "A card.")]
    [InlineData("/// <param name=\"title\">At the top.</param>\nNode Card(string title) => <p/>;\nNode A() => <Card ti$$tle=\"x\"/>;", "(prop) string title", "At the top.")]
    [InlineData("Node A() => <in$$put/>;", "<input>", "InputProps")]
    [InlineData("Node A() => <input dis$$abled/>;", "disabled", "bool")]
    [InlineData("Node A(string name) => <p>{name.Len$$gth}</p>;", "string.Length", "")]
    [InlineData("Node A(string name) => <p>{na$$me}</p>;", "string name", "")]
    public async Task HoverShows(string source, string code, string text)
    {
        var hover = await HoverAt(("Test.csxm", source));
        Assert.Contains(code, hover!.Contents.Value);
        Assert.Contains(text, hover.Contents.Value);
    }

    [Fact]
    public async Task No_hover_on_text() => Assert.Null(await HoverAt(("Test.csxm", "Node A() => <p>so$$me</p>;")));
}
