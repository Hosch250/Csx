namespace Csx.Compiler.Tests;

/// <summary>CSX1003, React's exhaustive-deps.</summary>
public class DepsTests
{
    [Theory]
    [InlineData("UseEffect(() => Show(id), [|[]|]);")]
    [InlineData("UseEffect(() => Show(id), [|Deps.Once|]);")]
    [InlineData("UseLayoutEffect(() => { Show(id); return () => { }; }, [|[user]|]);")]
    [InlineData("UseEffect(() => Show(user.Name), [|[user.Id]|]);")]
    [InlineData("var x = UseMemo(() => count + 1, [|[id]|]); Show(x);")]
    [InlineData("var f = UseCallback((int n) => n + count, [|[]|]); Show(f);")]
    [InlineData("UseEffect(async token => { await Task.Delay(id, token); }, [|[]|]);")]
    public Task Reports_what_is_left_out(string body) => Expect(body, "CSX1003");

    [Theory]
    [InlineData("UseEffect(() => Show(id), [id]);")]
    [InlineData("UseEffect(() => Show(id), Deps.None);")]
    [InlineData("UseEffect(() => Show(user.Name), [user]);")]
    [InlineData("UseEffect(() => Show(user.Name), [user.Name]);")]
    [InlineData("UseEffect(() => { var own = 1; setCount(own); dispatch(1); box.Current = 2; }, []);")]
    [InlineData("const int fixedValue = 1; UseEffect(() => Show(fixedValue), []);")]
    [InlineData("UseEffect(() => setCount(c => c + 1), Deps.Once);")]
    public Task Accepts_complete_and_stable_deps(string body) => Expect(body);

    private static Task Expect(string body, params string[] ids) => Harness.Expect($$"""
        record User(int Id, string Name);
        static class Helpers { public static void Show(object? x) { } }
        Node A(int id, User user) {
          var (count, setCount) = UseState(0);
          var (sum, dispatch) = UseReducer((int s, int a) => s + a, 0);
          var box = UseRef(0);
          {{body.Replace(" Show(", " Helpers.Show(")}}
          return <p>{count}{sum}</p>;
        }
        """, ids);
}
