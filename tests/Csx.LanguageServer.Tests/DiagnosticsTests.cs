namespace Csx.LanguageServer.Tests;

public class DiagnosticsTests
{
    private const string Card = "Node Card(string title, Children children = default) => <p>{title}</p>;\n";

    [Theory]
    [InlineData("Node A() => <Card/>;", "CS7036 'Card' <Card> is missing the required prop 'title'.")]
    [InlineData("Node A() => <Card title=\"x\" size={3}/>;", "CS1739 'size' <Card> has no prop 'size'.")]
    [InlineData("Node A() => <dvi/>;", "CS0117 'dvi' HTML has no element '<dvi>'. The name of a component starts with an uppercase letter.")]
    [InlineData("Node A() => <p clas=\"x\"/>;", "CS0117 'clas' <p> has no attribute 'clas'.")]
    [InlineData("Node A() => <Crad/>;", "CS0103 'Crad' There's no component 'Crad' here. Check the name, or add a using directive for its namespace.")]
    [InlineData("Node A() => <Card title={5}/>;", "CS1503 '5' ")]
    [InlineData("Node A() => <p>{nope}</p>;", "CS0103 'nope' The name 'nope' does not exist in the current context")]
    [InlineData("Node A() => <p>x;", "CSX0001 '<p' The element '<p>' is never closed.")]
    [InlineData("Node A() { if (true) UseState(0); return <p/>; }", "CSX1001 ")]
    [InlineData("Node a() => <p/>;", "CSX0301 'a' ")]
    public async Task One_error(string source, string expected)
    {
        var found = await (await TestWorkspace.CreateAsync(Card + source)).DiagnosticsAsync();
        Assert.StartsWith(expected, Assert.Single(found));
    }

    [Fact]
    public async Task None_in_correct_code() => Assert.Empty(await (await TestWorkspace.CreateAsync(
        Card + "Node A() {\n  var (n, setN) = UseState(0);\n  return <Card title=\"x\"><b onClick={() => setN(c => c + 1)}>{n}</b></Card>;\n}")).DiagnosticsAsync());

    [Fact]
    public async Task A_syntax_error_leaves_the_errors_of_other_components()
    {
        var found = await (await TestWorkspace.CreateAsync("Node A() { return <p>{nope}</p> }\nNode B() => <p>{nada}</p>;")).DiagnosticsAsync();
        Assert.Collection(found, e => Assert.StartsWith("CS1002", e), e => Assert.StartsWith("CS0103 'nada'", e));
    }

    [Fact]
    public async Task Follow_changes_in_other_files_and_projects()
    {
        var workspace = await TestWorkspace.CreateAsync(
            ("Test.csxm", "using Lib;\nNode A() => <><Card title=\"x\"/><Box id=\"b\"/></>;$$"), ("Card.csxm", Card), ("Lib/Box.csxm", "public Node Box() => <p/>;"));
        Assert.StartsWith("CS1739 'id'", Assert.Single(await workspace.DiagnosticsAsync()));
        // A [Rest] parameter in a library changes how the app's files are lowered.
        await workspace.ChangeAsync("Lib/Box.csxm", "public Node Box([Rest] Html.HtmlProps? rest) => <p {...rest}/>;");
        Assert.Empty(await workspace.DiagnosticsAsync());
        await workspace.ChangeAsync("Card.csxm", "Node Card(string name) => <p>{name}</p>;");
        Assert.StartsWith("CS1739 'title'", Assert.Single(await workspace.DiagnosticsAsync()));
    }

    [Fact]
    public async Task Contexts_in_both_kinds_of_file_are_completed() => Assert.Empty(await (await TestWorkspace.CreateAsync(
        ("Test.csxm", "public partial class One : Context<int> { public static int Default => 1; }\nNode A() => <One value={Two.Use()}><p>{One.Use()}</p></One>;"),
        ("Two.cs", "namespace App; public partial class Two : Context<int> { public static int Default => 2; }"))).DiagnosticsAsync());
}
