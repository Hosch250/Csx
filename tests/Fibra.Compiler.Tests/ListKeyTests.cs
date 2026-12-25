namespace Fibra.Compiler.Tests;

/// <summary>CSX1201.</summary>
public class ListKeyTests
{
    private static Task Expect(string child, params string[] ids) => Harness.Expect($$"""
        Node Card(string title, Children children = default) => <p>{title}{children}</p>;
        Node List<T>(IEnumerable<T> items, Func<T, Node> children) => <ul>{items.Select(children)}</ul>;
        Node A(IReadOnlyList<int> all, Html.LiProps li, Card.Props card, bool on) => <ul>{{child}}</ul>;
        """, ids);

    [Theory]
    [InlineData("{all.Select(i => <[|li|]>{i}</li>)}")]
    [InlineData("{all.Select(i => <[|li|] className=\"a\" data-key=\"b\"/>)}")]
    [InlineData("{all.Select(i => <[|Card|] title=\"a\"/>)}")]
    [InlineData("{all.Select(i => <[|Card|] {...card}/>)}")]
    [InlineData("{all.Select(i => [|<><li/|]></>)}")] // From the start of the tag.
    [InlineData("{all.Select(i => { if (i > 1) return <li key={i}/>; return <[|li|]/>; })}")]
    [InlineData("{all.Select(i => on ? <li key={i}/> : <[|li|]/>)}")]
    [InlineData("{all.Select((i, n) => i switch { 1 => null, _ => <[|li|]/> })}")]
    [InlineData("{new Node[] { <[|li|]/>, \"text\" }}")]
    public Task Reports_elements_without_a_key(string child) => Expect(child, "CSX1201");

    private static Task ExpectInBody(string body, params string[] ids) => Harness.Expect($$"""
        Node A(IReadOnlyList<int> all, bool on) {
          var rows = new List<Node>();
          var cells = new Node?[5];
          {{body}}
          return <ul>{rows}{cells}</ul>;
        }
        """, ids);

    [Theory]
    [InlineData("foreach (var i in all) rows.Add(<[|li|]/>);")]
    [InlineData("for (var i = 0; i < 5; i++) { if (on) rows.Insert(0, <[|li|]/>); }")]
    [InlineData("for (var i = 0; i < 5; i++) cells[i] = on ? <[|li|]/> : null;")]
    [InlineData("var more = rows.Append(<[|li|]/>);")]
    [InlineData("var list = System.Collections.Immutable.ImmutableList<Node>.Empty; list = list.Add(<[|li|]/>);")]
    [InlineData("var q = from i in all select <[|li|]/>;")]
    [InlineData("var q = from i in all where i > 1 orderby i select i > 2 ? <li key={i}/> : <[|li|]/>;")]
    [InlineData("var q = from i in all group i by i % 2 into g select <[|li|]/>;")]
    [InlineData("IEnumerable<Node> More() { foreach (var i in all) yield return <[|li|]/>; } rows.AddRange(More());")]
    public Task Reports_loops_and_queries(string body) => ExpectInBody(body, "CSX1201");

    [Theory]
    [InlineData("foreach (var i in all) rows.Add(<li key={i}/>);")]
    [InlineData("rows.Add(\"text\");")]
    [InlineData("cells[0] = <li key=\"a\"/>;")]
    [InlineData("var names = new Dictionary<string, Node>(); names[\"a\"] = <li/>; names.Add(\"b\", <li/>);")]
    [InlineData("var q = from i in all select <li key={i}/>;")]
    [InlineData("var q = from i in all select new { i, Icon = <b/> };")]
    [InlineData("var q = from i in all let icon = <b/> select <li key={i}>{icon}</li>;")]
    [InlineData("IEnumerable<Node> More() { foreach (var i in all) yield return <li key={i}/>; } rows.AddRange(More());")]
    public Task Accepts_keys_in_loops_and_queries(string body) => ExpectInBody(body);

    [Theory]
    [InlineData("{all.Select(i => <li key={i}>{i}</li>)}")]
    [InlineData("{all.Select(i => <Card key={i} title=\"a\"><li/><li/></Card>)}")]
    [InlineData("{all.Select(i => <Card {...card} key={i}/>)}")]
    [InlineData("{all.Select(i => <Fragment key={i}><li/></Fragment>)}")]
    [InlineData("{all.Select(i => <li {...li}/>)}")]
    [InlineData("<li/><li/>")]
    [InlineData("{on ? <li/> : null}")]
    [InlineData("<List items={all}>{i => <li/>}</List>")]
    [InlineData("{string.Join(\", \", all.Select(i => i.ToString()))}")]
    public Task Accepts_keys_and_what_is_not_a_list(string child) => Expect(child);
}
