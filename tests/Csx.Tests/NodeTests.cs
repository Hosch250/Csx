using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Csx.Tests;

public class NodeTests
{
    private static string Render(Node? node)
    {
        var host = new FakeHost();
        new Root(host).Render(node);
        return host.Commits.Single();
    }

    [Fact]
    public void Lists_render_in_order()
    {
        int[] items = [1, 2, 3];
        var elements = Render(Html.div(null, Html.Child(items.Select(i => i == 2 ? null : Html.p(null, $"item {i}")))));
        Assert.True(elements.IndexOf("item 1") < elements.IndexOf("item 3"));
        Assert.DoesNotContain("item 2", elements);

        Func<int, Node> render = i => $"item {i}";
        Assert.Contains("item 3", Render(Html.Child(items.Select(render))));
        Func<int, Node?> renderNullable = i => i == 2 ? null : $"item {i}";
        Assert.Contains("item 3", Render(Html.Child(items.Select(renderNullable))));
        Assert.Contains("item 1", Render(new List<Node> { "item 1", 2 }));
    }

    [Fact]
    public void Lists_are_copied_when_the_element_is_created()
    {
        List<Node> items = ["before"];
        var element = Html.div(null, Html.Child(items));
        items[0] = "after";
        Assert.Contains("before", Render(element));
    }

    [Theory]
    [InlineData(true, "Loading")]
    [InlineData(false, "done")]
    public void A_ternary_can_mix_kinds(bool loading, string expected) =>
        Assert.Contains(expected, Render(Html.Child(loading ? "Loading" : Html.p(null, "done"))));

    [Fact]
    public void Null_renders_nothing()
    {
        Assert.Equal("", Render(Html.Child(null)));
        Assert.Equal("", Render(Html.Child((string?)null)));
    }

    [Fact]
    public void Numbers_use_the_current_culture_and_their_own_precision()
    {
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
        try
        {
            Assert.EndsWith("\u0003\0\0\00,1\u0005\0\0\0\0\u0001\0\0\0", Render(Html.Child(0.1f)));
            Assert.Contains("1,5", Render(Html.Child(1.5m)));
        }
        finally { CultureInfo.CurrentCulture = previous; }
        Assert.Contains("a", Render(Html.Child('a')));
    }

    [Theory]
    [InlineData("1", true)]
    [InlineData("true", false)]
    [InlineData("System.DateTime.Now", false)]
    [InlineData("new object()", false)]
    public void Only_renderable_types_compile(string expression, bool compiles)
    {
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create("Test",
            [CSharpSyntaxTree.ParseText($"class C {{ object? M() => Csx.Html.Child({expression}); }}",
                new CSharpParseOptions(LanguageVersion.Preview))],
            references, new(OutputKind.DynamicallyLinkedLibrary));
        var errors = compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.Id);
        Assert.Equal(compiles ? [] : ["CS1503"], errors);
    }
}
