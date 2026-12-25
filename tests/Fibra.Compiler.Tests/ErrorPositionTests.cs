namespace Fibra.Compiler.Tests;

/// <summary>Errors from the C# compiler must point at what the user wrote (spec 6.4).</summary>
public class ErrorPositionTests
{
    private const string Greeting = "Node Greeting(string name, int age = 18, Children children = default) => <p>{name}{age}{children}</p>;\nNode Childless() => <p/>;\n";

    [Fact]
    public Task Valid_code_has_no_errors_or_warnings() => Harness.Expect(Greeting + """
        Node App() {
          var (count, setCount) = UseState(0);
          return (
            <div>
              <Greeting name="Ann" age={count}>Hi <span/>{null}</Greeting>
              <button onClick={() => setCount(c => c + 1)} disabled data-id={1}>Go</button>
              <>{count > 0 ? "some" : <p>none</p>}</>
              <ul>{new[] { 1, 2 }.Select(i => <li key={i}>{i}</li>)}</ul>
            </div>
          );
        }
        """);

    // The start is exact. Where the lowering writes its own token, such as "Create" or "true", the width is that token's.
    [Theory]
    [InlineData("<p>{[|missing|]}</p>", "CS0103")]
    [InlineData("<p>{[|true|]}</p>", "CS1503")]
    [InlineData("<p>\n  {1}\n    {[|DateTime.Now|]}</p>", "CS1503")]
    [InlineData("<[|blink|]/>", "CS0117")]
    [InlineData("<p [|colour|]=\"red\"/>", "CSX0201")]
    [InlineData("<p id={[|5|]}/>", "CS0029")]
    [InlineData("<p [|id/>|]", "CS0029")]
    [InlineData("<p onClick={e => F(e.[|Oops|])}/>", "CS1061")]
    [InlineData("<[|Greeti|]ng/>", "CS7036")]
    [InlineData("<Greeting name=\"a\" [|nmae|]=\"b\"/>", "CS1739")]
    [InlineData("<Greeting name={[|5|]}/>", "CS1503")]
    [InlineData("<[|Childles|]s>text</Childless>", "CS1739")]
    [InlineData("<p><[|Childles|]s {...new Childless.Props()}>text</Childless></p>", "CS0117")]
    [InlineData("<[|Missing|]/>", "CS0103")]
    [InlineData("<Greeting {...new Greeting.Props { name = \"a\" }} [|nmae|]=\"b\"/>", "CS0117")]
    public Task Csharp_errors_point_at_the_markup(string markup, string id) => Harness.Expect(
        Greeting + $"Node App() {{ void F(double x) {{ }} F(0); return {markup}; }}", id);

    [Theory]
    [InlineData("Node A() => <Label>text</Label>;", 1, 19)]
    [InlineData("Node A() => <Label>\n  text {1}<b/>\n</Label>;", 2, 2)]
    public async Task Content_of_the_wrong_type_is_reported_where_it_starts(string source, int line, int column)
    {
        var result = await Harness.Compile(new() { ["Test.csxm"] = "Node Label(int children) => <p>{children}</p>;\n" + source });
        var error = Assert.Single(result.Diagnostics);
        Assert.Equal(("CS9174", "/app/Test.csxm", new(line, column)), (error.Id, error.Location.GetMappedLineSpan().Path, error.Location.GetMappedLineSpan().StartLinePosition));
    }

    [Fact]
    public Task Errors_in_a_signature_are_reported_there() => Harness.Expect(
        "Node A(int a = [|Missing|]) => <p>{a}</p>;", "CS0103");

    [Fact]
    public Task Errors_in_types_are_reported_there() => Harness.Expect(
        "public record State(int Count) { int X => [|missing|]; }\nNode A() => <p/>;", "CS0103");

    [Fact]
    public Task Csharp_syntax_errors_are_reported_once() => Harness.Expect(
        "Node A() { var x = 1 [|return|] <p>{x}</p>; }", "CS1002");

    [Theory]
    [InlineData("Node A() => <p>[|{|]1</p>;", "CSX0004")]
    [InlineData("Node A() => (\n  [|<p|]>text\n);\nNode B() => <A/>;", "CSX0001")]
    public Task Markup_errors_do_not_cause_others(string source, string id) => Harness.Expect(source, id);

    [Theory]
    [InlineData("[|int|] Helper() => 1;", "CSX0302")]
    [InlineData("Node [|app|]() => <p/>;", "CSX0301")]
    [InlineData("Node A(int [|key|]) => <p>{key}</p>;", "CSX0307")]
    [InlineData("Node A([|string|] @ref) => <p>{@ref}</p>;", "CSX0303")]
    [InlineData("Node A([Rest] [|int|] a) => <p>{a}</p>;", "CSX0306")]
    [InlineData("Node A([Rest] Html.HtmlProps? a, [|[Rest] Html.HtmlProps? b|]) => <p {...a}{...b}/>;", "CSX0305")]
    [InlineData("[|int x = 5;|]", "CSX0308")]
    [InlineData("Node A(string? x) => <p>{x}</p>; Node B(A.Props p) => <A [|y|]=\"1\" {...p}/>;", "CS1739")]
    [InlineData("Node A(string? x) => <p>{x}</p>; Node B(A.Props p) => <A {...p} [|data-y|]=\"1\"/>;", "CSX0006")]
    [InlineData("Node A(string? x) => <p>{x}</p>; Node B() => <A [|data-x|]=\"1\"/>;", "CSX0006")]
    [InlineData("Node A() => <p [|accept-charset|]=\"1\"/>;", "CSX0006")]
    public Task Declaration_rules(string source, string id) => Harness.Expect(source, id);
}
