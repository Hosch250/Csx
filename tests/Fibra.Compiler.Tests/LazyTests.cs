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

    /// <summary>The app is one assembly, which loads at startup. Only apps are both programs and marked for browsers.</summary>
    [Theory]
    [InlineData("Page()", true, OutputKind.ConsoleApplication, "CSX0313")]
    [InlineData("Page<T>(T value)", true, OutputKind.ConsoleApplication, "CSX0313")]
    [InlineData("Page()", false, OutputKind.ConsoleApplication)]
    [InlineData("Page()", true, OutputKind.DynamicallyLinkedLibrary)]
    public async Task Lazy_has_no_effect_in_the_app_itself(string component, bool isForBrowsers, OutputKind kind, params string[] expected)
    {
        var program = (isForBrowsers ? "[assembly: System.Runtime.Versioning.SupportedOSPlatform(\"browser\")]\n" : "") + (kind == OutputKind.ConsoleApplication ? "return;" : "");
        var app = await Harness.Compile(new() { ["Program.cs"] = program, ["Page.csxm"] = $"[Lazy] public Node {component} => <p/>;" }, kind: kind);
        Assert.Equal(expected, app.Diagnostics.Select(d => d.Id));
        // On the component's name in the .csxm file.
        Assert.All(app.Diagnostics, d => Assert.Equal(("Page.csxm", 19), (Path.GetFileName(d.Location.GetMappedLineSpan().Path), d.Location.GetMappedLineSpan().StartLinePosition.Character)));
    }

    /// <summary>With FibraExperimentalSplitting. They needn't be public, and there's no warning that [Lazy] has no effect.</summary>
    [Fact]
    public async Task An_app_that_is_split_keeps_the_code_of_lazy_components_apart()
    {
        var app = await Harness.Compile(new()
        {
            ["Program.cs"] = "[assembly: System.Runtime.Versioning.SupportedOSPlatform(\"browser\")]\nawait App.Page.Preload(); await App.Rows.Preload();",
            ["Home.csxm"] = "Node Home(Page.Props all) => <><Page id={1}/><Page {...all} title=\"b\"/><Rows items={[1]}>{n => <b>{n}</b>}</Rows></>;",
            ["Page.csxm"] = "public record Row(int Id);\n[Lazy, Memo] Node Page(int id, string title = \"a\", Row? row = null) { if (id > 0) UseState(1); return title; }",
            ["Rows.csxm"] = "[Lazy] public Node Rows<T>(IReadOnlyList<T> items, Func<T, Node> children) where T : notnull => <ul>{items.Select(children)}</ul>;",
        }, kind: OutputKind.ConsoleApplication, splitsLazy: true);
        // The rules for hooks still look at the body.
        Assert.Equal(["CSX1001"], app.Diagnostics.Select(d => d.Id));

        var code = app.Compilation.GetTypeByMetadataName("App.__PageCode")!;
        Assert.Equal(["LazyCodeAttribute", "MemoAttribute"], code.GetAttributes().Select(a => a.AttributeClass!.Name).Where(name => name != "EditorBrowsableAttribute").Order());
        Assert.Empty(app.Compilation.GetTypeByMetadataName("App.Page")!.GetMembers("Body"));
        Assert.DoesNotContain(app.Compilation.Assembly.GetAttributes(), a => a.AttributeClass!.Name == "LazyAssemblyAttribute");
    }

    [Fact]
    public Task Lazy_components_must_be_public() => Harness.Expect("[Lazy] Node [|Page|]() => <p/>;", "CSX0312");
}
