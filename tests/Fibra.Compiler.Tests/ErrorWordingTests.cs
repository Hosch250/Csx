using Fibra.Compiler;

namespace Fibra.Compiler.Tests;

/// <summary>What a build says about the errors that the C# compiler finds (spec 9.4). The editor's tests are in DiagnosticsTests.</summary>
public class ErrorWordingTests
{
    private const string Card = "Node Card(string title, Children children = default) => <p>{title}</p>;\nNode Badge(string? color) => <b className={color}/>;\n";

    [Theory]
    [InlineData("Node A() => <Card/>;", "<Card> is missing the required prop 'title'.")]
    [InlineData("Node A() => <p>{1 > 0 ? <Card/> : null}</p>;", "<Card> is missing the required prop 'title'.")]
    [InlineData("Node A() => <Card title=\"x\" size={3}/>;", "<Card> has no prop 'size'.")]
    [InlineData("Node A() => <Badge color=\"red\">New</Badge>;", "<Badge> takes no children.")]
    [InlineData("Node A() =>\n  <Badge>\n    {1}<b/>\n  </Badge>;", "<Badge> takes no children.")]
    [InlineData("Node A(Badge.Props p) => <Badge {...p}>New</Badge>;", "<Badge> takes no children.")]
    [InlineData("Node A() => <Badge>{() => 1}</Badge>;", "<Badge> takes no children.")]
    [InlineData("Node A() => <dvi/>;", "HTML has no element '<dvi>'. The name of a component starts with an uppercase letter.")]
    [InlineData("Node A() =>\n  <Crad/>;", "There's no component 'Crad' here. Check the name, or add a using directive for its namespace.")]
    [InlineData("Node A(Setter<int> setN) => <b onClick={() => setN(n => n + 1)}/>;", "A setter takes the new value. To pass an updater, use 'setN.Update(…)'.")]
    [InlineData("Node A(Fibra.Setter<int> setN) { setN((n) => n + 1); return <p/>; }", "A setter takes the new value. To pass an updater, use 'setN.Update(…)'.")]
    // Roslyn's words are already right.
    [InlineData("Node A() => <Nope.Card/>;", null)]
    [InlineData("Node A() => <p>{nope}</p>;", null)]
    [InlineData("Node A() => <p>{string.Nope}</p>;", null)]
    [InlineData("Node A(Action<int> f) { f(n => n + 1); return <p/>; }", null)]
    public async Task Wording(string source, string? expected)
    {
        source = Card + source;
        var error = Assert.Single((await Harness.Compile(new() { ["Test.csxm"] = source })).Diagnostics);
        var start = error.Location.GetMappedLineSpan().StartLinePosition;
        Assert.Equal(expected, ErrorWording.ForBuild(error.Id, error.GetMessage(), source, start.Line + 1, start.Character + 1));
    }
}
