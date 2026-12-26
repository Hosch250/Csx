using Fibra.LanguageServer.Formatting;
using Fibra.LanguageServer.Protocol;
using Microsoft.CodeAnalysis.Text;

namespace Fibra.LanguageServer.Tests;

public class FormattingTests
{
    private static async Task<string> Format(string source, int tabSize = 2, bool insertSpaces = true, string? range = null)
    {
        var workspace = await TestWorkspace.CreateAsync(source);
        var text = workspace.File.Text;
        TextSpan? span = range is null ? null : new(source.IndexOf(range, StringComparison.Ordinal), range.Length);
        var edits = await DocumentFormatting.GetAsync(workspace.Snapshot, workspace.File, new(tabSize, insertSpaces), span, default);
        return text.WithChanges(edits.Select(e => new TextChange(text.ToSpan(e.Range), e.NewText))).ToString();
    }

    /// <summary>Also checks that formatting the result changes nothing.</summary>
    private static async Task Expect(string source, string expected)
    {
        Assert.Equal(expected, await Format(source));
        Assert.Equal(expected, await Format(expected));
    }

    [Theory]
    [InlineData("[*.csxm]\nindent_size = 3", "   ")]
    [InlineData("[*]\nindent_style = tab", "\t")]
    [InlineData("[*.csxm]\nindent_size = tab\ntab_width = 8", "        ")]
    [InlineData("[*.cs]\nindent_size = 8", "    ")]
    public async Task The_editorconfig_wins_from_the_editor(string config, string indentation)
    {
        var workspace = await TestWorkspace.CreateAsync(("Test.csxm", "Node A() {\nreturn <p/>;\n}\n"), (".editorconfig", "root = true\n" + config));
        var edits = await DocumentFormatting.GetAsync(workspace.Snapshot, workspace.File, new(4, true), null, default);
        Assert.Equal(indentation, Assert.Single(edits).NewText.TrimStart('\n'));
    }

    [Fact]
    public Task Indents_elements_text_and_close_tags() => Expect(
        "Node A(int n) {\nreturn (\n<div>\n<h3>Title</h3>\n      some text\n   {n}\n\n        <p>\n  x</p>\n    </div>\n      );\n}\n",
        "Node A(int n) {\n  return (\n    <div>\n      <h3>Title</h3>\n      some text\n      {n}\n\n      <p>\n        x</p>\n    </div>\n  );\n}\n");

    [Fact]
    public Task Cleans_up_tags() => Expect(
        "Node A(int n) => <div   id = \"a\"    title={ n.ToString( ) }  ><br   /><hr/><p {  ...null } hidden   >{ n+1 }</p  ></div>;",
        "Node A(int n) => <div id=\"a\" title={n.ToString()}><br /><hr/><p {...null} hidden>{n + 1}</p></div>;");

    [Fact]
    public Task Aligns_attributes_with_the_first_one() => Expect(
        "Node A() => (\n  <input id=\"a\"\n  title=\"b\"\n      hidden/>\n);",
        "Node A() => (\n  <input id=\"a\"\n         title=\"b\"\n         hidden/>\n);");

    [Fact]
    public Task Indents_attributes_that_all_have_their_own_line() => Expect(
        "Node A() => (\n  <div\n  id=\"a\"\n      title=\"b\"\n      >\n  x\n  </div>\n);",
        "Node A() => (\n  <div\n    id=\"a\"\n    title=\"b\"\n  >\n    x\n  </div>\n);");

    [Fact]
    public Task Indents_CSharp_in_holes() => Expect(
        "Node A(List<int> all) {\n  return (\n    <ul onClick={() => {\n    all.Clear();\n        if (true) {\n   all.Add( 1 );\n   }\n    }}>\n    {all.Select(i => (\n    <li key={i}>\n    {i}\n  </li>\n ))}\n    </ul>\n  );\n}",
        "Node A(List<int> all) {\n  return (\n    <ul onClick={() => {\n      all.Clear();\n      if (true) {\n        all.Add(1);\n      }\n    }}>\n      {all.Select(i => (\n        <li key={i}>\n          {i}\n        </li>\n      ))}\n    </ul>\n  );\n}");

    [Fact]
    public Task Indents_both_sides_of_a_condition() => Expect(
        "Node A(bool ok) => (\n<p>\n{ok ? (\n<a>\nx\n</a>\n) : (\n<b/>\n)}\n</p>\n);",
        "Node A(bool ok) => (\n  <p>\n    {ok ? (\n      <a>\n        x\n      </a>\n    ) : (\n      <b/>\n    )}\n  </p>\n);");

    [Fact]
    public Task Keeps_a_hole_that_starts_on_a_new_line() => Expect(
        "Node A(int n) => (\n  <p>\n    {\n  n+1\n   }\n  </p>\n);",
        "Node A(int n) => (\n  <p>\n    {\n      n + 1\n    }\n  </p>\n);");

    [Fact]
    public Task Keeps_comments() => Expect(
        "// a\nNode A(int n) => (\n  <p /* b */ id=\"x\">\n {/* c\n  * d\n  */}\n    {n // e\n    }\n  </p>\n);",
        "// a\nNode A(int n) => (\n  <p /* b */ id=\"x\">\n    {/* c\n     * d\n     */}\n    {n // e\n    }\n  </p>\n);");

    [Fact]
    public Task Keeps_spaces_that_show() => Expect(
        "Node A(int n) => <p>a  b {n} <b>c</b> d</p>;", "Node A(int n) => <p>a  b {n} <b>c</b> d</p>;");

    [Fact]
    public Task Keeps_the_text_of_strings() => Expect(
        "Node A() => (\n<p title=\"a\n  b\">\n{@\"x\n  y\"}\n{\"\"\"\n  z\n  \"\"\"}\n</p>\n);",
        "Node A() => (\n  <p title=\"a\n  b\">\n    {@\"x\n  y\"}\n    {\"\"\"\n  z\n  \"\"\"}\n  </p>\n);");

    [Fact]
    public Task Keeps_method_chains() => Expect(
        "Node A(List<int> all) => (\n  <p>\n  {all\n    .Where(i => i>1)\n    .Count()}\n  </p>\n);",
        "Node A(List<int> all) => (\n  <p>\n    {all\n      .Where(i => i > 1)\n      .Count()}\n  </p>\n);");

    [Fact]
    public Task Keeps_braces_on_their_own_lines_when_the_file_does_that() => Expect(
        "Node A(int n)\n{\nif (n>1)\n{\nreturn null;\n}\n  return <p onClick={() =>\n{\nn++;\n}}/>;\n}",
        "Node A(int n)\n{\n  if (n > 1)\n  {\n    return null;\n  }\n  return <p onClick={() =>\n  {\n    n++;\n  }}/>;\n}");

    [Fact]
    public Task Formats_fragments_type_arguments_and_everything_around_components() => Expect(
        "using System ;\nnamespace My.App ;\n\npublic record Item( int Id );\n\npublic Node Table<T>(T item) =>\n<p/>;\n\nNode A() => (\n<>\n<Table<int>   item={ 1 }/>\n</>\n);",
        "using System;\nnamespace My.App;\n\npublic record Item(int Id);\n\npublic Node Table<T>(T item) =>\n  <p/>;\n\nNode A() => (\n  <>\n    <Table<int> item={1}/>\n  </>\n);");

    [Fact]
    public Task Formats_components_after_a_class_in_a_declared_namespace() => Expect(
        "// a\nusing System ;\n\nnamespace  My.App ; // b\nusing System.Text ;\n\nstatic class Item {\npublic static int X( ) => 1;\n}\n\nNode A(int n)  {\nreturn <p/>;\n}",
        "// a\nusing System;\n\nnamespace My.App; // b\nusing System.Text;\n\nstatic class Item {\n  public static int X() => 1;\n}\n\nNode A(int n) {\n  return <p/>;\n}");

    [Fact]
    public async Task Uses_the_line_breaks_and_tabs_of_the_file() => Assert.Equal(
        "Node A() {\r\n\treturn (\r\n\t\t<p>\r\n\t\t\tx\r\n\t\t</p>\r\n\t);\r\n}\r\n",
        await Format("Node A() {\r\nreturn (\r\n<p>\r\nx   \r\n</p>\r\n);\r\n}\r\n", 4, insertSpaces: false));

    [Fact]
    public async Task A_range_changes_nothing_outside_it() => Assert.Equal(
        "Node A() => <p  id=\"a\"/>;\nNode B() => <p id=\"b\"/>;\nNode C() => <p  id=\"c\"/>;",
        await Format("Node A() => <p  id=\"a\"/>;\nNode B() => <p  id=\"b\"/>;\nNode C() => <p  id=\"c\"/>;", range: "Node B() => <p  id=\"b\"/>;"));

    [Fact]
    public Task Attributes_of_an_unknown_component_are_fine() =>
        Expect("Node A() =>   <Missing aria-label=\"x\"/>;", "Node A() => <Missing aria-label=\"x\"/>;");

    [Theory]
    [InlineData("Node A() =>   <p>x;")]
    [InlineData("Node A() {   return <p/> }")]
    [InlineData("Node A() =>   <p id=\"a\" id=\"b\"/>;")]
    public async Task A_file_with_syntax_errors_stays_as_it_is(string source) => Assert.Equal(source, await Format(source));

    [Fact]
    public async Task The_samples_are_formatted_already_and_come_back_from_no_indentation()
    {
        var root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "Fibra.slnx"))) root = Path.GetDirectoryName(root)!;
        foreach (var path in Directory.EnumerateFiles(Path.Combine(root, "samples"), "*.csxm", SearchOption.AllDirectories))
        {
            var source = await File.ReadAllTextAsync(path);
            Assert.Equal(source, await Format(source));
            Assert.Equal(source, await Format(string.Join('\n', source.Split('\n').Select(line => line.TrimStart()))));
        }
    }
}
