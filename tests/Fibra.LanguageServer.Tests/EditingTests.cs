using Fibra.LanguageServer.Features;

namespace Fibra.LanguageServer.Tests;

/// <summary>Renaming, close tags and colors.</summary>
public class EditingTests
{
    private static async Task ExpectRename(string newName, params (string Name, string Before, string After)[] files)
    {
        var workspace = await TestWorkspace.CreateAsync([.. files.Select(f => (f.Name, f.Before))]);
        var changed = await workspace.RenameAsync(newName);
        Assert.Equal(files.ToDictionary(f => f.Name.Replace("Lib/", ""), f => f.After), changed);
    }

    [Fact]
    public Task A_component_in_every_file_with_both_tags() => ExpectRename("Panel",
        ("Test.csxm", "Node Ca$$rd(Children children) => <p/>;\nNode A() => <Card><Card/></Card>;", "Node Panel(Children children) => <p/>;\nNode A() => <Panel><Panel/></Panel>;"),
        ("Other.csxm", "Node B() => <Card>x</Card>;\nNode C(Card.Props p) => <Card {...p}/>;", "Node B() => <Panel>x</Panel>;\nNode C(Panel.Props p) => <Panel {...p}/>;"));

    [Fact]
    public Task A_component_from_a_close_tag() => ExpectRename("Panel",
        ("Test.csxm", "Node Card(Children children) => <p/>;\nNode A() => <Card>x</C$$ard>;", "Node Panel(Children children) => <p/>;\nNode A() => <Panel>x</Panel>;"));

    [Fact]
    public Task A_qualified_component() => ExpectRename("Panel",
        ("Test.csxm", "Node A() => <Lib.Ca$$rd>x</Lib.Card>;", "Node A() => <Lib.Panel>x</Lib.Panel>;"),
        ("Lib/Card.csxm", "public Node Card(Children children) => <p/>;", "public Node Panel(Children children) => <p/>;"));

    [Fact]
    public Task A_lazy_component() => ExpectRename("Report",
        ("Test.csxm", "Node A() => <Lib.Pa$$ge id={1}/>;", "Node A() => <Lib.Report id={1}/>;"),
        ("Lib/Page.csxm", "[Lazy] public Node Page(int id) => <p/>;", "[Lazy] public Node Report(int id) => <p/>;"));

    [Fact]
    public async Task A_lazy_component_of_an_app_that_is_split()
    {
        await ExpectRename("Report", ("Test.csxm", "[Lazy] Node Pa$$ge(int id) => <p>{id}</p>;\nNode A() => <Page id={1}/>;", "[Lazy] Node Report(int id) => <p>{id}</p>;\nNode A() => <Report id={1}/>;"));
        await ExpectRename("nr", ("Test.csxm", "[Lazy] Node Page(int id) => <p>{id}</p>;\nNode A() => <Page i$$d={1}/>;", "[Lazy] Node Page(int nr) => <p>{nr}</p>;\nNode A() => <Page nr={1}/>;"));
    }

    [Theory]
    [InlineData("string title", "title=\"x\"", "string label", "label=\"x\"")]
    [InlineData("int title = 5", "title={3}", "int label = 5", "label={3}")]
    public Task A_prop(string before, string use, string after, string useAfter) => ExpectRename("label",
        ("Test.csxm", $"Node Card({before.Replace("title", "ti$$tle")}) => <p>{{title}}</p>;", $"Node Card({after}) => <p>{{label}}</p>;"),
        ("Other.csxm", $"Node B() => <Card {use}/>;", $"Node B() => <Card {useAfter}/>;"));

    [Fact]
    public Task A_prop_to_a_keyword_gets_an_at_sign_only_in_CSharp() => ExpectRename("checked",
        ("Test.csxm", "Node Box(bool on) => <input checked={on}/>;\nNode A() => <Box o$$n/>;", "Node Box(bool @checked) => <input checked={@checked}/>;\nNode A() => <Box checked/>;"));

    [Fact]
    public Task A_prop_from_a_keyword() => ExpectRename("on",
        ("Test.csxm", "Node Box(bool @checked) => <p>{@checked.ToString()}</p>;\nNode A() => <Box che$$cked={true}/>;", "Node Box(bool on) => <p>{on.ToString()}</p>;\nNode A() => <Box on={true}/>;"));

    [Fact]
    public Task A_state_setter() => ExpectRename("setN",
        ("Test.csxm", "Node A() {\n  var (n, set$$Count) = UseState(0);\n  return <p onClick={() => setCount(c => c + 1)}>{n}</p>;\n}", "Node A() {\n  var (n, setN) = UseState(0);\n  return <p onClick={() => setN(c => c + 1)}>{n}</p>;\n}"));

    [Fact]
    public Task An_html_element_changes_only_its_own_tags() => ExpectRename("section",
        ("Test.csxm", "Node A() => <d$$iv><div/></div>;", "Node A() => <section><div/></section>;"));

    [Theory]
    [InlineData("Node Ca$$rd() => <p/>;", "card")]
    [InlineData("Node Ca$$rd() => <p/>;", "a b")]
    [InlineData("Node A(string s) => <p>{s.Len$$gth}</p>;", "Size")]
    public async Task What_cannot_be_renamed(string source, string newName)
    {
        var workspace = await TestWorkspace.CreateAsync(source);
        await Assert.ThrowsAsync<ArgumentException>(() => Rename.GetEditAsync(workspace.Snapshot, workspace.File, workspace.Caret, newName, default));
    }

    [Theory]
    [InlineData("Node A() => <div>$$;", "</div>")]
    [InlineData("Node A() => <div><div>$$</div>;", "</div>")]
    [InlineData("Node A() {\n  return (\n    <Lib.Card title=\"x\">$$\n  );\n}", "</Lib.Card>")]
    [InlineData("Node A() => <>$$;", "</>")]
    [InlineData("Node A() => <div>$$</div>;", null)]
    [InlineData("Node A() => <div/>$$;", null)]
    [InlineData("Node A() => <p onClick={() =>$$ 1}/>;", null)]
    [InlineData("Node A(int a) => <p>{a >$$ 1}</p>;", null)]
    public async Task Close_tag_after_an_open_tag(string source, string? expected)
    {
        var workspace = await TestWorkspace.CreateAsync(source);
        Assert.Equal(expected, TagEditing.CloseTagFor(workspace.File, workspace.Caret));
    }

    [Fact]
    public async Task Colors_only_names_in_CSharp()
    {
        var workspace = await TestWorkspace.CreateAsync("Node B(int n) => <p title=\"x\">{n}</p>;\nNode A() => <B n={1}></B>;");
        var data = (await Coloring.GetAsync(workspace.Snapshot, workspace.File, default)).Data;
        var tokens = new List<string>();
        var (line, character) = (0, 0);
        foreach (var token in data.Chunk(5))
        {
            (line, character) = (line + token[0], token[0] == 0 ? character + token[1] : token[1]);
            tokens.Add($"{workspace.File.Text.ToString(new(workspace.File.Text.Lines[line].Start + character, token[2]))} {Coloring.TokenTypes[token[3]]}");
        }
        Assert.Equal(["B class", "n parameter", "n parameter", "A class", "B class", "B class"], tokens);
    }
}
