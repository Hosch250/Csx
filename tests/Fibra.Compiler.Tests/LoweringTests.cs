using Microsoft.CodeAnalysis;

namespace Fibra.Compiler.Tests;

public class LoweringTests
{
    private static string LowerBody(string body) =>
        Lowering.Lower($"Node A() {{ {body} }}", new("A.csxm", "App", ComponentIndex.Empty)).Code;

    [Theory]
    [InlineData("var (x, setX) = UseState(0); setX(v => v + 1);", true)]
    [InlineData("var (x, setX) = State.UseState<int>(0); Action a = () => setX(v => v + 1);", true)]
    [InlineData("var (x, setX) = UseState(0); void F() { setX(delegate(int v) { return v; }); }", true)]
    [InlineData("var (x, setX) = UseState(0); setX(x + 1);", false)]
    [InlineData("var (x, setX) = UseState(0); Action<Action<Func<int, int>>> a = setX => setX(v => v);", false)]
    [InlineData("var (x, setX) = UseState(0); { void F(Action<Func<int, int>> setX) { setX(v => v); } }", false)]
    [InlineData("var (x, setX) = UseOther(0); setX(v => v);", false)]
    [InlineData("var (setX, y) = UseState(0); setX(v => v);", false)]
    public void Rewrites_updaters_only_on_tracked_setters(string body, bool rewritten) =>
        Assert.Equal(rewritten, LowerBody(body).Contains(".Update"));

    private const string Pickers = """
        Node Pick(Action<int> onPick, int size = 1) => <p>{size}</p>;
        Node MaybePick(Action<int>? onPick = null) => null;
        Node GenericPick<T>(T value, System.Action<T> onPick) => null;
        Node Change(Setter<int> onPick) => <button onClick={() => onPick.Update(x => x + 1)}/>;
        """;

    [Theory]
    [InlineData("<Pick onPick={setX}/>", true)]
    [InlineData("<Pick size={2} onPick={ setX }/>", true)]
    [InlineData("<MaybePick onPick={setX}/>", true)]
    [InlineData("<GenericPick value={x} onPick={setX}/>", true)]
    [InlineData("<Pick {...props} onPick={setX}/>", true)]
    [InlineData("<Pick onPick={setX} {...props}/>", true)]
    [InlineData("<ul>{new[] { 1 }.Select(i => <Pick key={i} onPick={setX}/>)}</ul>", true)]
    [InlineData("<Pick onPick={y => setX(y)}/>", false)]
    [InlineData("<Pick onPick={other}/>", false)]
    [InlineData("<Change onPick={setX}/>", false)]
    public async Task Setters_convert_for_props_that_are_an_action(string markup, bool converted)
    {
        var result = await Harness.Compile(new()
        {
            ["Pickers.csxm"] = Pickers,
            ["A.csxm"] = $$"""Node A(Pick.Props props, Action<int> other) { var (x, setX) = UseState(0); return <>{x}{{markup}}</>; }""",
        });
        Assert.Empty(result.Diagnostics);
        Assert.Equal(converted, result.Compilation.SyntaxTrees.Single(t => t.FilePath.EndsWith("A.csxm.g.cs")).ToString().Contains(".Invoke"));
    }

    [Fact]
    public async Task Setters_convert_for_components_of_a_library_too()
    {
        var library = await Harness.Compile(new() { ["Pickers.csxm"] = Pickers.Replace("Node ", "public Node ") }, assemblyName: "Pickers");
        using var image = new MemoryStream();
        library.Compilation.Emit(image);
        var result = await Harness.Compile(new()
        {
            ["A.csxm"] = "Node A() { var (x, setX) = UseState(0); return <>{x}<Pick onPick={setX}/><MaybePick onPick={setX}/><Change onPick={setX}/></>; }",
        }, libraries: MetadataReference.CreateFromImage(image.ToArray()));
        Assert.Empty(result.Diagnostics);
    }

    [Fact]
    public Task A_converted_setter_needs_no_deps() => Harness.Expect("""
        Node Pick(Action<int> onPick) => null;
        Node A() {
          var (x, setX) = UseState(0);
          var picker = UseMemo<Node>(() => <Pick onPick={setX}/>, []);
          return <>{x}{picker}</>;
        }
        """);

    [Fact]
    public async Task Namespaces_follow_folders_unless_declared()
    {
        var result = await Harness.Compile(new()
        {
            ["Pages/My Page/One.csxm"] = "Node One() => <p/>;",
            ["Two.csxm"] = "namespace Other;\npublic Node Two() => <p/>;",
        });
        Assert.Empty(result.Diagnostics);
        Assert.NotNull(result.Compilation.GetTypeByMetadataName("App.Pages.My_Page.One"));
        Assert.Equal(Accessibility.Public, result.Compilation.GetTypeByMetadataName("Other.Two")!.DeclaredAccessibility);
    }

    [Theory]
    [InlineData("public static class Item { public static int X() => 1; }")]
    [InlineData("public record Item { public int X { get; init; } }")]
    [InlineData("public struct Item { public int X; }")]
    [InlineData("public interface Item { int X { get; } }")]
    [InlineData("public partial class Item : Context<string> { public static string Default => \"\"; }")]
    [InlineData("public record Item(int X);")]
    [InlineData("public enum Item { X }")]
    public async Task Types_can_come_before_components_in_a_declared_namespace(string type)
    {
        var result = await Harness.Compile(new() { ["A.csxm"] = $"namespace Other;\n\n{type}\n\npublic Node One() => <p/>;\n{type.Replace("Item", "Item2")}\n[Memo] Node Two() {{ return <One/>; }}" });
        Assert.Empty(result.Diagnostics);
        Assert.All(["One", "Two", "Item", "Item2"], name => Assert.NotNull(result.Compilation.GetTypeByMetadataName($"Other.{name}")));
    }

    [Fact]
    public Task Errors_below_a_declared_namespace_are_where_they_belong() => Harness.Expect("""
        namespace Other;
        using System.Text;
        static class Item { public static int X() => [|missing|]; }
        Node A() => <p>{[|unknown|]}</p>;
        """, "CS0103", "CS0103");

    [Theory]
    [InlineData("namespace Other\nNode A() => <p/>;")]
    [InlineData("namespace ;\nNode A() => <p/>;")]
    [InlineData("namespace One;\nnamespace Two;\nNode A() => <p/>;")]
    public async Task Wrong_namespace_lines_are_errors(string source) =>
        Assert.NotEmpty((await Harness.Compile(new() { ["A.csxm"] = source })).Diagnostics);

    [Fact]
    public async Task Design_time_builds_get_signatures_only()
    {
        var result = await Harness.Compile(new() { ["A.csxm"] = "Node A(string name) => <p>{missing}</p>;" }, designTime: true);
        Assert.Empty(result.Diagnostics);
        Assert.NotNull(result.Compilation.GetTypeByMetadataName("App.A"));
    }

    [Fact]
    public async Task Rest_attributes_work_across_assemblies()
    {
        var library = await Harness.Compile(new()
        {
            ["Button.csxm"] = "namespace Ui; public Node Button(string look, [Rest] Html.ButtonProps? rest) => <button className={look} {...rest}/>;",
        });
        Assert.Empty(library.Diagnostics);
        var image = new MemoryStream();
        Assert.True(library.Compilation.Emit(image).Success);

        var app = await Harness.Compile(
            new() { ["App.csxm"] = "using Ui;\nNode Page() => <Button look=\"a\" type=\"submit\" onClick={e => Console.Write(e.ClientX)} data-x=\"1\"/>;" },
            libraries: MetadataReference.CreateFromImage(image.ToArray()));
        Assert.Empty(app.Diagnostics);
    }

    [Fact]
    public Task Optional_props_can_be_strings_without_a_warning() =>
        Harness.Expect("Node A(string empty = \"Nothing\") => <p>{empty}</p>;");

    [Fact]
    public Task Props_can_be_documented_in_a_library() => Harness.Expect("""
        /// <summary>A box.</summary>
        /// <param name="title">Shown at the top.</param>
        public Node Box(string title) => <p>{title}</p>;
        """);
}
