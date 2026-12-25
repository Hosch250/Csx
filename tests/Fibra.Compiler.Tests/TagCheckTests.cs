namespace Fibra.Compiler.Tests;

/// <summary>CSX0201, CSX0304 and CSX0311: errors that the lowering reports in place of C#'s own.</summary>
public class TagCheckTests
{
    [Theory]
    [InlineData("<p [|clas|]=\"a\"/>", "<p> has no attribute 'clas'. Did you mean 'className'?")]
    [InlineData("<p [|class|]=\"a\"/>", "<p> has no attribute 'class'. Did you mean 'className'?")]
    [InlineData("<label [|for|]=\"a\"/>", "<label> has no attribute 'for'. Did you mean 'htmlFor'?")]
    [InlineData("<button [|onclick|]={() => { }}/>", "<button> has no attribute 'onclick'. Did you mean 'onClick'?")]
    [InlineData("<p [|href|]=\"a\"/>", "<p> has no attribute 'href'.")]
    [InlineData("<Box [|sizes|]=\"a\"/>", "<Box> has no attribute 'sizes'. Did you mean 'size'?")]
    public async Task Unknown_attributes(string markup, string message)
    {
        const string box = "Node Box([Rest] Html.InputProps? rest) => <input {...rest}/>;\n";
        await Harness.Expect($"{box}Node A() => {markup};", "CSX0201");
        var result = await Harness.Compile(new() { ["A.csxm"] = $"{box}Node A() => {markup.Replace("[|", "").Replace("|]", "")};" });
        Assert.StartsWith(message, Assert.Single(result.Diagnostics).GetMessage());
    }

    [Fact]
    public Task Components_check_their_own_props() => Harness.Expect("Node Box() => <p/>;\nNode A() => <Box [|clas|]=\"a\"/>;", "CS1739");

    private const string List = "Node List<T>(IEnumerable<T> items, Func<T, Node> children) => <ul>{items.Select(children)}</ul>;\n";

    [Theory]
    [InlineData("[|text|]")]
    [InlineData("[|<li/>|]")]
    [InlineData("[|{render}|]")]
    [InlineData("[|{i => <li key={i}/>}{i => <li key={i}/>}|]")]
    public Task Content_must_be_the_function(string content) => Harness.Expect(
        $"{List}Node A(Func<int, Node> render) => <List items={{new[] {{ 1 }}}}>{content}</List>;", "CSX0311");

    [Theory]
    [InlineData("<List items={new[] { 1 }}>{i => <li key={i}/>}</List>")]
    [InlineData("<List items={new[] { 1 }} children={render}/>")]
    public Task Functions_are_fine(string markup) => Harness.Expect($"{List}Node A(Func<int, Node> render) => {markup};");

    [Fact]
    public async Task Content_of_a_component_with_the_same_name_as_one_that_takes_a_function()
    {
        var result = await Harness.Compile(new()
        {
            ["A/Box.csxm"] = "Node Box(Func<int, Node> children) => <p>{children(1)}</p>;",
            ["B/Box.csxm"] = "Node Box(Children children) => <p>{children}</p>;\nNode Use() => <Box>text</Box>;",
        });
        Assert.Empty(result.Diagnostics);
    }

    [Theory]
    [InlineData("public record Order(int Id);", "record 'Order' in Types.cs")]
    [InlineData("public enum Order { A }", "enum 'Order' in Types.cs")]
    [InlineData("public delegate void Order();", "delegate 'Order' in Types.cs")]
    [InlineData("public class Order { }", "class 'Order' in Types.cs")]
    public async Task Names_that_clash_with_a_type(string type, string other)
    {
        var result = await Harness.Compile(new() { ["Order.csxm"] = "Node Order() => <p/>;", ["Types.cs"] = $"namespace App; {type}" });
        var error = Assert.Single(result.Diagnostics);
        Assert.Equal("CSX0304", error.Id);
        Assert.StartsWith($"The component 'Order' has the same name as the {other}.", error.GetMessage());
    }

    [Fact]
    public async Task Two_components_with_one_name_are_both_reported_and_the_first_still_works()
    {
        var result = await Harness.Compile(new()
        {
            ["One.csxm"] = "Node Order() => <p/>;", ["Two.csxm"] = "Node Order(int id) => <p>{id}</p>;", ["Use.csxm"] = "Node A() => <Order/>;",
        });
        Assert.Equal(["CSX0304", "CSX0304"], result.Diagnostics.Select(d => d.Id));
    }

    [Fact]
    public Task In_one_file() => Harness.Expect("record Order(int Id);\nNode [|Order|](int id) => <p>{id}</p>;", "CSX0304");

    [Theory]
    [InlineData("namespace Other; public record Order(int Id);")]
    [InlineData("namespace App; public record Order<T>(T Id);")]
    [InlineData("namespace App; partial class Order { public const int Size = 1; }")]
    [InlineData("namespace App; public class Outer { public record Order(int Id); }")]
    public async Task Names_that_do_not_clash(string code) =>
        Assert.Empty((await Harness.Compile(new() { ["Order.csxm"] = "Node Order() => <p/>;", ["Types.cs"] = code })).Diagnostics);
}
