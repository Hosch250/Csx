namespace Csx.Compiler.Tests;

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
