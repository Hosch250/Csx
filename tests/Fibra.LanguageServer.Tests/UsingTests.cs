using Fibra.LanguageServer.Features.Usings;
using Fibra.LanguageServer.Protocol;
using Microsoft.CodeAnalysis.Text;

namespace Fibra.LanguageServer.Tests;

public class UsingTests
{
    private static readonly (string, string) Button = ("Lib/Button.csxm", "public Node Button(string? title = null) => <p/>;");

    [Theory]
    [InlineData("Node A() => <p/>;", "using M;\n\nNode A() => <p/>;")]
    [InlineData("using A;\nusing Z;\n\nNode A() => <p/>;", "using A;\nusing M;\nusing Z;\n\nNode A() => <p/>;")]
    [InlineData("using System;\nusing A;\nusing B;", "using System;\nusing A;\nusing B;\nusing M;\n", "using System;\nusing A;\nusing B;\nusing M;")]
    [InlineData("using System.Text;\nusing Z;\n", "using System.Text;\nusing M;\nusing Z;\n")]
    [InlineData("using Z;\nusing A;\nNode A() => <p/>;", "using Z;\nusing A;\nusing M;\nNode A() => <p/>;")]
    [InlineData("global using Z;\nusing static A.B;\n", "global using Z;\nusing M;\nusing static A.B;\n")]
    [InlineData("using X = A.B;\n", "using M;\nusing X = A.B;\n")]
    [InlineData("namespace N;\nusing Z;\nNode A() => <p/>;", "namespace N;\nusing M;\nusing Z;\nNode A() => <p/>;")]
    [InlineData("namespace N;\nNode A() => <p/>;", "using M;\n\nnamespace N;\nNode A() => <p/>;")]
    [InlineData("// License\n// More\n\nNode A() => <p/>;", "// License\n// More\n\nusing M;\n\nNode A() => <p/>;")]
    [InlineData("// About A\nNode A() => <p/>;", "using M;\n\n// About A\nNode A() => <p/>;")]
    [InlineData("/// <summary>A</summary>\r\nNode A() => <p/>;", "using M;\r\n\r\n/// <summary>A</summary>\r\nNode A() => <p/>;")]
    public void Where_a_directive_goes(string source, string expected, string? alternative = null)
    {
        var text = SourceText.From(source);
        var edit = UsingDirectives.Add(text, "M");
        Assert.Contains(text.Replace(text.ToSpan(edit.Range), edit.NewText).ToString(), new[] { expected, alternative });
    }

    [Fact]
    public async Task A_tag_whose_short_name_is_taken_gets_the_full_one()
    {
        var workspace = await TestWorkspace.CreateAsync(("Test.csxm", "enum Button { }\nNode A() => <Bu$$/>;"), Button);
        var item = (await workspace.CompleteAsync()).Single(i => i.LabelDetails?.Description == "Lib");
        Assert.Equal(("Button", "Lib.Button"), (item.Label, item.TextEdit!.NewText));
        Assert.Null(item.AdditionalTextEdits);
    }

    [Theory]
    [InlineData("Node A() {\n  var x = immutableLi$$;\n  return <p/>;\n}", "ImmutableList", "using System.Collections.Immutable;\n\nNode A() {\n  var x = ImmutableList;\n  return <p/>;\n}")]
    [InlineData("Node A(StringB$$ x) => <p/>;", "StringBuilder", "using System.Text;\n\nNode A(StringBuilder x) => <p/>;")]
    [InlineData("Node A() => <p>{new StringB$$}</p>;", "StringBuilder", "using System.Text;\n\nNode A() => <p>{new StringBuilder}</p>;")]
    [InlineData("Node A() => <p>{Fil$$}</p>;", "File", "Node A() => <p>{System.IO.File}</p>;")]
    public async Task CSharp_types(string source, string name, string expected)
    {
        var workspace = await TestWorkspace.CreateAsync(source);
        var item = (await workspace.CompleteAsync()).Single(i => i.Label == name && i.LabelDetails is not null);
        Assert.Equal(expected, workspace.Apply([item.TextEdit!, .. item.AdditionalTextEdits ?? []]));
    }

    /// <summary>Otherwise the editor filters the first list, which can't have the types yet.</summary>
    [Theory]
    [InlineData("Node A() => <p>{$$}</p>;", true)]
    [InlineData("Node A() => <p>{Str$$}</p>;", false)]
    [InlineData("Node A(string a) => <p>{a.$$}</p>;", false)]
    public async Task The_editor_asks_again_after_the_first_letter(string source, bool expected) =>
        Assert.Equal(expected, (await (await TestWorkspace.CreateAsync(source)).CompletionListAsync()).IsIncomplete);

    [Theory]
    [InlineData("Node A(string a) => <p>{a.S$$}</p>;")]
    [InlineData("Node A(string S$$) => <p/>;")]
    [InlineData("Node A() {\n  var S$$\n  return <p/>;\n}")]
    [InlineData("using S$$;\nNode A() => <p/>;")]
    [InlineData("Node A() => <p>{\"S$$\"}</p>;")]
    [InlineData("Node A() => <p>S$$</p>;")]
    [InlineData("Node A() => <p S$$/>;")]
    public async Task No_types_where_there_cannot_be_one(string source) =>
        Assert.DoesNotContain(await (await TestWorkspace.CreateAsync(source)).CompleteAsync(), i => i.LabelDetails is not null);

    [Theory]
    [InlineData("Node A() => <Button title=\"x\"/>;", "using Lib;")]
    [InlineData("Node A() => <Button>x</Button>;", "using Lib;")]
    [InlineData("Node A() => <p>{ImmutableList.Create(1).Count}</p>;", "using System.Collections.Immutable;")]
    [InlineData("Node A(ImmutableList<int> x) => <p/>;", "using System.Collections.Immutable;")]
    [InlineData("Node A(int[] x) => <p>{x.ToImmutableList().Count}</p>;", "using System.Collections.Immutable;")]
    [InlineData("[Description(\"x\")] Node A() => <p/>;", "using System.ComponentModel;")]
    public async Task Quick_fix(string source, string title)
    {
        var fixes = await (await TestWorkspace.CreateAsync(("Test.csxm", source), Button)).FixAsync();
        Assert.Equal(title + "\n\n" + source, fixes[title]);
        Assert.Single(fixes);
    }

    [Fact]
    public async Task Each_namespace_with_the_name_is_a_fix()
    {
        var fixes = await (await TestWorkspace.CreateAsync("Node A(Timer x) => <p/>;")).FixAsync();
        Assert.Equal(["using System.Threading;", "using System.Timers;"], fixes.Keys);
    }

    [Theory]
    [InlineData("Node A() => <Missing/>;")]
    [InlineData("Node A() => <StringBuilder/>;")]
    [InlineData("Node A(string x) => <p>{x.Missing()}</p>;")]
    [InlineData("Node A(string x) => <p>{x.Length.Missing}</p>;")]
    [InlineData("Node A(int x) => <p>{x + \"a\" - 1}</p>;")]
    public async Task No_fix(string source) => Assert.Empty(await (await TestWorkspace.CreateAsync(("Test.csxm", source), Button)).FixAsync());

    [Fact]
    public async Task A_fixed_file_has_no_errors()
    {
        var workspace = await TestWorkspace.CreateAsync(("Test.csxm", "Node A() => <Button title=\"x\"/>;"), Button);
        await workspace.ChangeAsync("Test.csxm", (await workspace.FixAsync()).Values.Single());
        Assert.Empty(await workspace.DiagnosticsAsync());
    }
}
