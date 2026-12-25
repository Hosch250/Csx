namespace Fibra.Compiler.Tests;

/// <summary>Markup right after a cast is one clear error, and comparisons stay comparisons (spec 3.1).</summary>
public class CastTests
{
    [Theory]
    [InlineData("[|(Node?)<path|] d=\"M0 0\"/>")]
    [InlineData("[|(Node)<p|]/>")]
    [InlineData("[|(Node) <p|]>text <b/></p>")]
    [InlineData("[|(Fibra.Node)<p|]/>")]
    [InlineData("[|(Node?)<|]>text</>")]
    [InlineData("true ? [|(Node?)<p|]/> : null")]
    [InlineData("<p>{[|(Node)<b|]/>}</p>")]
    public Task Markup_after_a_cast(string markup) => Harness.Expect($"Node A() => {markup};", "CSX0009");

    [Fact]
    public Task A_cast_inside_a_cast() => Harness.Expect("Node A() => [|(Node)<p|]>{[|(Node)<b|]/>}</p>;", "CSX0009", "CSX0009");

    [Theory]
    [InlineData("(string)<p/>")]
    [InlineData("(List<Node>)<p/>")]
    [InlineData("(Node[])<p/>")]
    [InlineData("(object)(Node)<p/>")]
    public void Any_type_is_recognized(string markup) =>
        Assert.Equal("CSX0009", Assert.Single(Parser.Parse($"Node A() => {markup};").Diagnostics).Id);

    [Theory]
    [InlineData("(Node?)<path d=\"M0 0\"/>", "(Node?)(<path …/>)")]
    [InlineData("(Node)<p>text</p>", "(Node)(<p>…</p>)")]
    [InlineData("(Node)<p id=\"a\">text</p>", "(Node)(<p …>…</p>)")]
    [InlineData("(Node)<></>", "(Node)(<>…</>)")]
    public void The_message_shows_the_fix(string markup, string shown)
    {
        var error = Assert.Single(Parser.Parse($"Node A() => {markup};").Diagnostics);
        Assert.Equal($"To cast markup, put it in parentheses: {shown}.", error.Message);
    }

    [Fact]
    public Task Casts_with_parentheses() => Harness.Expect("Node A() => <p>{(Node)(<b/>)}{(Node?)(<i>text</i>)}</p>;");

    [Theory]
    [InlineData("(count) <limit")]
    [InlineData("(count) <limit && limit > count")]
    [InlineData("(count + 1) <limit")]
    [InlineData("(items[0]) <limit")]
    [InlineData("(items.Length) <limit")]
    [InlineData("(int)(count) <limit")]
    [InlineData("Math.Abs(count) <limit")]
    [InlineData("default(int) <limit")]
    [InlineData("sizeof(int) <limit")]
    public Task Comparisons(string comparison) => Harness.Expect(
        $"Node A(int count, int limit) {{ int[] items = [1]; bool less = {comparison}; return <p>{{less}}{{items.Length}}</p>; }}".Replace("{less}", "{less ? 1 : 2}"));

    [Fact]
    public Task Comparisons_before_other_markup() => Harness.Expect(
        "Node A(int count, int limit) => <p>{(count) <limit ? <b>less</b> : <i/>}</p>;");
}
