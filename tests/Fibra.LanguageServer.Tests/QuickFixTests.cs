using Fibra.CodeFixes;
using Fibra.LanguageServer.Workspaces;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Fibra.LanguageServer.Tests;

public class QuickFixTests
{
    private const string Types = "public record Order(int Id, string Name);\npublic record Named(string Name);\n";

    /// <summary>Applies the only fix at the caret, and checks that what it fixes is gone.</summary>
    private static async Task Expect(string before, string after)
    {
        var workspace = await TestWorkspace.CreateAsync(before);
        var fix = Assert.Single(await workspace.FixesAsync());
        Assert.True(fix.IsPreferred);
        Assert.Equal(after, workspace.Apply(fix));

        await workspace.ChangeAsync("Test.csxm", after);
        Assert.DoesNotContain(await workspace.DiagnosticsAsync(), d => d.StartsWith(fix.Diagnostics[0].GetProperty("code").GetString() + " ") || d.StartsWith("CS0") || d.StartsWith("CS1"));
    }

    private static Task ExpectInBody(string before, string after) => Expect(
        $"Node A(int id, string name) {{\n  var (count, setCount) = UseState(0);\n  {before}\n  return <p>{{count}}</p>;\n}}",
        $"Node A(int id, string name) {{\n  var (count, setCount) = UseState(0);\n  {after}\n  return <p>{{count}}</p>;\n}}");

    [Theory]
    [InlineData("UseEffect(() => Console.Write(id), [$$]);", "UseEffect(() => Console.Write(id), [id]);")]
    [InlineData("UseEffect(() => Console.Write(id), Deps.On$$ce);", "UseEffect(() => Console.Write(id), [id]);")]
    [InlineData("UseEffect(() => Console.Write(id + name), [na$$me]);", "UseEffect(() => Console.Write(id + name), [name, id]);")]
    public Task Missing_deps(string before, string after) => ExpectInBody(before, after);

    [Fact]
    public async Task Each_missing_dep_has_a_fix()
    {
        var workspace = await TestWorkspace.CreateAsync("Node A(int id, string name) { UseEffect(() => Console.Write(id + name), [$$]); return <p/>; }");
        Assert.Equal(["Add 'id' to the deps", "Add 'name' to the deps"], (await workspace.FixesAsync()).Select(f => f.Title));
    }

    [Theory]
    [InlineData("Action a = () => { setCount(1); set$$Count(count + 1); };", "Action a = () => { setCount(1); setCount(c => c + 1); };")]
    [InlineData("Action a = () => { var c = 1; setCount(c); set$$Count(count * count + c); };", "Action a = () => { var c = 1; setCount(c); setCount(previous => previous * previous + c); };")]
    public Task Stale_state(string before, string after) => ExpectInBody(before, after);

    [Fact]
    public async Task An_updater_cannot_wait() => Assert.Empty(await (await TestWorkspace.CreateAsync(
        "Node A(Func<Task<int>> load) { var (n, setN) = UseState(0); Func<Task> a = async () => set$$N(n + await load()); return <p>{n}</p>; }")).FixesAsync());

    [Fact]
    public Task An_effect_without_a_token() => ExpectInBody(
        "Use$$Effect(async () => { await Task.Delay(1); }, []);", "UseEffect(async cancel => { await Task.Delay(1); }, []);");

    [Fact]
    public Task A_transition_that_must_wait() => Expect(
        "Node A() { var (p, start) = UseTransition(); return <button onClick={() => start(as$$ync () => await Task.Delay(1))}/>; }",
        "Node A() { var (p, start) = UseTransition(); return <button onClick={() => start.Async(async () => await Task.Delay(1))}/>; }");

    [Fact]
    public async Task StartTransition_has_nothing_that_waits() => Assert.Empty(await (await TestWorkspace.CreateAsync(
        "Node A() => <button onClick={() => StartTransition(as$$ync () => await Task.Delay(1))}/>;")).FixesAsync());

    [Theory]
    [InlineData("var (a, setA) = Use$$State<List<int>>([]);", "var (a, setA) = UseState<ImmutableList<int>>([]);")]
    [InlineData("var (a, setA) = Use$$State<int[]>([]);", "var (a, setA) = UseState<ImmutableArray<int>>([]);")]
    [InlineData("var (a, setA) = Use$$State<System.Collections.Generic.List<int>?>(null);", "var (a, setA) = UseState<ImmutableList<int>?>(null);")]
    public Task Mutable_state(string before, string after) => Expect(
        $"Node A() {{\n  {before}\n  return <p/>;\n}}", $"using System.Collections.Immutable;\n\nNode A() {{\n  {after}\n  return <p/>;\n}}");

    [Fact]
    public async Task No_other_type_for_state_with_a_comparer()
    {
        var workspace = await TestWorkspace.CreateAsync(
            "Node A() { var (a, _) = Use$$State<List<int>>([], EqualityComparer<List<int>>.Default); return <p/>; }");
        Assert.StartsWith("CSX1301", Assert.Single(await workspace.DiagnosticsAsync()));
        Assert.Empty(await workspace.FixesAsync());
    }

    [Fact]
    public Task An_import_goes_among_the_others() => Expect(
        "using System.Text;\r\n\r\nNode A() { var (a, _) = Use$$State<List<int>>([]); return <p/>; }",
        "using System.Collections.Immutable;\r\nusing System.Text;\r\n\r\nNode A() { var (a, _) = UseState<ImmutableList<int>>([]); return <p/>; }");

    [Fact]
    public Task An_updater_for_a_setter_from_a_prop() => Expect(
        "Node A(Setter<int> setN) => <p onClick={() => setN(n =$$> n + 1)}/>;", "Node A(Setter<int> setN) => <p onClick={() => setN.Update(n => n + 1)}/>;");

    [Theory]
    [InlineData("all.Select(o => <l$$i>{o.Name}</li>)", "all.Select(o => <li key={o.Id}>{o.Name}</li>)")]
    [InlineData("all.Select((o, i) => <l$$i title=\"x\"/>)", "all.Select((o, i) => <li key={o.Id} title=\"x\"/>)")]
    [InlineData("all.Select(o => <$$><li/></>)", "all.Select(o => <Fragment key={o.Id}><li/></Fragment>)")]
    [InlineData("all.Select(o => <R$$ow order={o}/>)", "all.Select(o => <Row key={o.Id} order={o}/>)")]
    [InlineData("all.Select(o => o.Name).Select(n => <l$$i>{n}</li>)", "all.Select(o => o.Name).Select(n => <li key={n}>{n}</li>)")]
    [InlineData("all.GroupBy(o => o.Name).Select(g => <l$$i/>)", "all.GroupBy(o => o.Name).Select(g => <li key={g.Key}/>)")]
    [InlineData("from o in all where o.Id > 1 select <l$$i/>", "from o in all where o.Id > 1 select <li key={o.Id}/>")]
    public Task A_missing_key(string before, string after) => Expect(
        $"{Types}Node Row(Order order) => <p/>;\nNode A(Order[] all) => <ul>{{{before}}}</ul>;", $"{Types}Node Row(Order order) => <p/>;\nNode A(Order[] all) => <ul>{{{after}}}</ul>;");

    [Fact]
    public Task A_missing_key_in_a_loop() => Expect(
        Types + "Node A(Order[] all) { var rows = new List<Node>(); foreach (var o in all) rows.Add(<l$$i/>); return <ul>{rows}</ul>; }",
        Types + "Node A(Order[] all) { var rows = new List<Node>(); foreach (var o in all) rows.Add(<li key={o.Id}/>); return <ul>{rows}</ul>; }");

    [Theory]
    [InlineData("Node A(Order[] all) => <ul>{from o in all from n in o.Name select <l$$i/>}</ul>;")]
    [InlineData("Node A(Named[] all) => <ul>{all.Select(o => <l$$i/>)}</ul>;")]
    [InlineData("Node A(Order[] all) => <ul>{all.Select(_ => <l$$i/>)}</ul>;")]
    [InlineData("Node A(Order[] all) => <ul>{all.SelectMany(o => new Node[] { <l$$i/> })}</ul>;")]
    public async Task No_key_to_add(string source)
    {
        var workspace = await TestWorkspace.CreateAsync(Types + source);
        Assert.StartsWith("CSX1201", Assert.Single(await workspace.DiagnosticsAsync()));
        Assert.Empty(await workspace.FixesAsync());
    }

    [Theory]
    [InlineData("<p cla$$ss=\"x\"/>", "<p className=\"x\"/>")]
    [InlineData("<label fo$$r=\"x\"/>", "<label htmlFor=\"x\"/>")]
    [InlineData("<b on$$click={() => { }}/>", "<b onClick={() => { }}/>")]
    [InlineData("(No$$de)<p>x</p>", "(Node)(<p>x</p>)")]
    [InlineData("(Node)<$$p/>", "(Node)(<p/>)")]
    [InlineData("(Node$$?)<p id=\"a\"/>", "(Node?)(<p id=\"a\"/>)")]
    [InlineData("(Node)$$<>x</>", "(Node)(<>x</>)")]
    public Task Markup(string before, string after) => Expect($"Node A() => {before};", $"Node A() => {after};");

    [Fact]
    public Task A_function_as_children() => Expect(
        "Node List(int n, Func<int, Node> children) => children(n);\nNode A(Func<int, Node> f) => <List n={1}>{$$f}</List>;",
        "Node List(int n, Func<int, Node> children) => children(n);\nNode A(Func<int, Node> f) => <List n={1} children={f}/>;");

    [Fact]
    public async Task Nothing_where_nothing_is_wrong() => Assert.Empty(await (await TestWorkspace.CreateAsync("Node B() => <p cls=\"x\"/>;\nNode A() => <$$p/>;")).FixesAsync());

    /// <summary>In a .cs file, the editor's C# extension runs the fixes from the Fibra package.</summary>
    [Theory]
    [InlineData("var (count, setCount) = UseState(0); Action a = () => { setCount(1); setCount(count + 1); };", "var (count, setCount) = UseState(0); Action a = () => { setCount(1); setCount.Update(c => c + 1); };", "")]
    [InlineData("var (list, _) = UseState<List<int>>([]);", "var (list, _) = UseState<ImmutableList<int>>([]);", "using System.Collections.Immutable;\n")]
    public async Task In_CSharp_files(string before, string after, string import)
    {
        var workspace = await TestWorkspace.CreateAsync(("Test.csxm", ""), ("Hooks.cs", Hooks(before)));
        var document = workspace.Snapshot.Solution.Projects.SelectMany(p => p.Documents).Single(d => d.Name == "Hooks.cs");
        var compilation = await document.Project.GetCompilationAsync();
        var found = Assert.Single(await compilation!.WithAnalyzers(FibraTooling.Analyzers).GetAnalyzerDiagnosticsAsync());
        CodeFixProvider provider = new CodeFixProvider[] { new UseUpdaterFix(), new ImmutableStateFix() }.Single(p => p.FixableDiagnosticIds.Contains(found.Id));

        var actions = new List<CodeAction>();
        await provider.RegisterCodeFixesAsync(new(document, found, (action, _) => actions.Add(action), default));
        var changed = (await Assert.Single(actions).GetOperationsAsync(default)).OfType<ApplyChangesOperation>().Single().ChangedSolution;
        Assert.Equal(import + Hooks(after), (await changed.GetDocument(document.Id)!.GetTextAsync()).ToString());

        static string Hooks(string body) => $"namespace App;\npublic static class Hooks {{ public static void UseIt() {{ {body} }} }}\n";
    }
}
