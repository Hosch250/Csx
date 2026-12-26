using Microsoft.CodeAnalysis;

namespace Fibra.Compiler.Tests;

public class LazyTests
{
    private static async Task<(MetadataReference Reference, IReadOnlyList<Diagnostic> Diagnostics)> Library(string source)
    {
        var library = await Harness.Compile(new() { ["Reports.csxm"] = source }, assemblyName: "Reports");
        var image = new MemoryStream();
        library.Compilation.Emit(image);
        return (MetadataReference.CreateFromImage(image.ToArray()), library.Diagnostics);
    }

    [Fact]
    public async Task Apps_get_proxies_with_the_same_props()
    {
        var library = await Library("""
            namespace Reports;
            [Lazy] public Node ReportsPage(DateOnly from, int days = 7, string? title, [Rest] Html.HtmlProps? rest) => <p {...rest}>{title}{days}</p>;
            [Lazy] public Node Rows<T>(IReadOnlyList<T> items, Func<T, Node> children) where T : notnull => <ul>{items.Select(children)}</ul>;
            """);
        Assert.Empty(library.Diagnostics);
        var app = await Harness.Compile(new()
        {
            ["App.csxm"] = """
                using Reports;
                Node Page(DateOnly start) => (
                  <Suspense fallback="Loading…">
                    <button onMouseEnter={ReportsPage.Preload}>x</button>
                    <ReportsPage key="r" from={start} title="t" onClick={e => Console.Write(e.ClientX)}/>
                    <Rows items={new[] { 1, 2 }}>{n => <li key={n}>{n + 1}</li>}</Rows>
                  </Suspense>
                );
                """,
        }, libraries: library.Reference);
        Assert.Empty(app.Diagnostics);
        Assert.Equal("App", app.Compilation.GetTypeByMetadataName("Reports.ReportsPage")!.ContainingAssembly.Name);
    }

    [Fact]
    public async Task Other_types_of_the_lazy_project_cannot_be_used()
    {
        var library = await Library("namespace Reports; public record Row(int Id); [Lazy] public Node Page() => <p/>;");
        var app = await Harness.Compile(new() { ["App.csxm"] = "using Reports;\nNode A() => <p>{new Row(1).Id}</p>;" }, libraries: library.Reference);
        Assert.Equal("CSX0310", Assert.Single(app.Diagnostics).Id);
    }

    /// <summary>Fibra.Sdk adds the attribute to apps.</summary>
    [Theory]
    [InlineData("[assembly: System.Runtime.Versioning.SupportedOSPlatform(\"browser\")]", "CSX0310")]
    [InlineData("")]
    public async Task Programs_that_are_not_apps_can_use_them(string attribute, params string[] expected)
    {
        var library = await Library("namespace Reports; public record Row(int Id); [Lazy] public Node Page() => <p/>;");
        var program = await Harness.Compile(new() { ["Program.cs"] = attribute + "\n_ = new Reports.Row(1);" }, kind: OutputKind.ConsoleApplication, libraries: library.Reference);
        Assert.Equal(expected, program.Diagnostics.Select(d => d.Id));
    }

    [Fact]
    public Task Props_cannot_use_the_lazy_projects_own_types() => Harness.Expect("""
        public record Row(int Id);
        [Lazy] public Node Page([|IReadOnlyList<Row>|] rows) => <p>{rows.Count}</p>;
        """, "CSX0309");

    [Fact]
    public Task Lazy_components_must_be_public() => Harness.Expect("[Lazy] Node [|Page|]() => <p/>;", "CSX0312");
}
