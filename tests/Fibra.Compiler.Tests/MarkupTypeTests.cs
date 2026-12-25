namespace Fibra.Compiler.Tests;

/// <summary>What C# makes of lowered markup: typed events and refs, component values, HTML safety.</summary>
public class MarkupTypeTests
{
    [Theory]
    [InlineData("<input value=\"a\" onChange={e => set(e.Target.Value)}/>")]
    [InlineData("<input type=\"checkbox\" checked onChange={e => set(e.Target.Checked ? \"a\" : \"b\")}/>")]
    [InlineData("<select value=\"a\" onChange={e => set(e.Target.Value)}><option value=\"a\">A</option></select>")]
    [InlineData("<textarea onChange={async e => { await Task.Yield(); set(e.Target.Value); }}/>")]
    [InlineData("<form onSubmit={e => e.PreventDefault()} onChange={e => set(e.Target.TagName)}/>")]
    [InlineData("<form action=\"/save\"/>")]
    [InlineData("<form action={null}/>")]
    [InlineData("<form action={\"/save\"}/>")]
    [InlineData("<form action={() => set(\"\")}/>")]
    [InlineData("<form action={data => set(data.Get(\"name\") ?? \"\")}/>")]
    [InlineData("<form action={async () => { await Task.Yield(); }}/>")]
    [InlineData("<form action={async data => { await Task.Yield(); set(data.GetFile(\"f\")!.Name); }}/>")]
    [InlineData("<form action={async data => { if (data.GetFile(\"f\") is { Size: < 1000 } file) set((await file.Bytes()).Length + file.Name); }}/>")]
    [InlineData("<form action={Actions.Save}/>")]
    [InlineData("<form><button formAction={Actions.Save}/><input type=\"submit\" formAction={() => { }}/></form>")]
    [InlineData("<Submit formAction={Actions.Save}/>")]
    [InlineData("<Box value=\"a\" onChange={e => set(e.Target.Value)}/>")]
    [InlineData("<div style={new() { color = \"red\", marginTop = 8 }} onKeyDown={e => set(e.Key)} onScroll={() => set(\"\")}/>")]
    [InlineData("<svg viewBox=\"0 0 1 1\"><path d=\"M0 0\" strokeWidth={1.5}/></svg>")]
    [InlineData("<ErrorBoundary fallback={(error, reset) => <button onClick={reset}>{error.Message}</button>}><p/></ErrorBoundary>")]
    [InlineData("<Portal target={Document.Body}><p/></Portal>")]
    [InlineData("<a href=\"/javascript:\">ok</a>")]
    public Task Compiles(string markup) => Harness.Expect($$"""
        Node Box([Rest] Html.InputProps? rest) => <input {...rest}/>;
        Node Submit([Rest] Html.ButtonProps? rest) => <button {...rest}/>;
        static class Actions { public static async Task Save(FormData data) => await Task.Yield(); }
        Node A(Action<string> set) => {{markup}};
        """);

    [Fact]
    public Task Refs_are_typed_by_their_element() => Harness.Expect("""
        Node Field(Ref<HtmlInputElement>? @ref) => <input ref={@ref}/>;
        Node A() {
          var input = UseRef<HtmlInputElement>();
          var any = UseRef<HtmlElement>();
          return <div ref={any}><Field ref={input}/><input ref={any}/><p ref={[|input|]}/></div>;
        }
        """, "CS0029");

    [Fact]
    public Task Component_values_check_their_props() => Harness.Expect("""
        Node Header(string title, int level = 1) => <h1>{title}{level}</h1>;
        Node List<T>(IReadOnlyList<T> items) where T : notnull => <ul>{items.Count}</ul>;
        Node Layout(Component<Header.Props> header, Component<List<int>.Props> list) {
          var Header = header;
          var Ints = list;
          return <div><Header title="Orders"/><Ints items={[1]}/><Header level={2} title={[|5|]}/>{header.Create(title: "x")}</div>;
        }
        Node A() => <Layout header={Header.Component} list={List<int>.Component}/>;
        """, "CS1503");

    [Theory]
    [InlineData("<p [|dangerouslySetInnerHTML|]={new() { __html = \"<b>\" }}/>", "CSX0202")]
    [InlineData("<a href=[|\"JavaScript:void(0)\"|]>x</a>", "CSX0203")]
    [InlineData("<form action=[|{\" javascript:x\"}|]/>", "CSX0203")]
    public Task Unsafe_html_is_reported(string markup, string id) => Harness.Expect($"Node A() => {markup};", id);
}
