using Csx.Compiler;

namespace Csx.Tests;

public class CompilerTests
{
    private static string Lower(string body) =>
        Lowering.Lower($"Node Test() {{ return {body}; }}", "Test.csxm", "Tests");

    [Theory]
    [InlineData("Counter", "CounterSample")]
    [InlineData("Events", "EventsSample")]
    public void Checked_in_samples_are_up_to_date(string component, string sampleNamespace)
    {
        static string Read(string file) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, file));
        Assert.Equal(
            Read($"{component}.g.cs.txt").ReplaceLineEndings("\n"),
            Lowering.Lower(Read($"{component}.csxm"), $"{component}.csxm", sampleNamespace));
    }

    [Theory]
    [InlineData("<p>a  b</p>", "\"a  b\"")]
    [InlineData("<p>\n  one\n\n  two  \n</p>", "\"one two\"")]
    [InlineData("<p>a &amp; b</p>", "\"a & b\"")]
    [InlineData("<p title=\"x &lt; y\"/>", "new() { title = \"x < y\" }")]
    [InlineData("<button disabled/>", "new() { disabled = true }")]
    [InlineData("<p onClick={Save}/>", "onClick = global::Csx.Html.onClick.Of(Save)")]
    [InlineData("<p onKeyDown={e => F(e.Key)}/>", "onKeyDown = global::Csx.Html.onKeyDown.Of(e => F(e.Key))")]
    [InlineData("<p onClick={null}/>", "new() { onClick = null }")]
    [InlineData("<Panel onSave={Save}/>", "Panel.Create(onSave: Save)")]
    [InlineData("<p>{ok ? <span/> : null}</p>", "Html.Child(ok ? global::Csx.Html.span(null) : null)")]
    [InlineData("<div><Counter key={1}/></div>", "Counter.Create(key: 1)")]
    [InlineData("<p>{\"<b>}\"}</p>", "(\"<b>}\")")]
    [InlineData("a < b ? x : y", "a < b ? x : y")]
    [InlineData("new Dictionary<string, List<int>>()", "new Dictionary<string, List<int>>()")]
    [InlineData("\"<div>\" /* <p> */", "\"<div>\" /* <p> */")]
    public void Lowers(string source, string expected) => Assert.Contains(expected, Lower(source));

    [Fact]
    public void Comment_only_holes_render_nothing() =>
        Assert.Contains("global::Csx.Html.p(null)", Lower("<p>{/* } */}</p>"));

    [Fact]
    public void A_line_comment_in_a_hole_does_not_swallow_the_rest() =>
        Assert.Contains("(x // why\n", Lower("<p>{x // why\n}</p>"));

    [Theory]
    [InlineData("<div>\n  <p>\n</div>", 3, 1)]
    [InlineData("<div>\n  <p title=/>\n</div>", 2, 12)]
    [InlineData("<div>\n  {x\n", 2, 3)]
    public void Syntax_errors_have_a_position(string source, int line, int column)
    {
        var error = Assert.Throws<CsxSyntaxException>(() => Lowering.Lower("Node T() =>\n" + source, "T.csxm", "Tests"));
        Assert.Equal((line + 1, column), (error.Line, error.Column));
    }

    [Theory]
    [InlineData("int Test() { return 1; }", "CSX0302")]
    [InlineData("Node test() { return null; }", "CSX0301")]
    [InlineData("Node Test(string name) { return name; }", "aren't supported yet")]
    public void Rejects_invalid_components(string source, string message) =>
        Assert.Contains(message, Assert.Throws<InvalidOperationException>(() => Lowering.Lower(source, "T.csxm", "T")).Message);
}
