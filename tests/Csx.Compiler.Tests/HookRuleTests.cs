namespace Csx.Compiler.Tests;

public class HookRuleTests
{
    [Theory]
    [InlineData("if (on) { var (a, _) = [|UseState|](0); }")]
    [InlineData("var (a, _) = on ? [|UseState|](0) : [|UseState|](1);")]
    [InlineData("var b = on && [|UseState|](true).value;")]
    [InlineData("foreach (var i in new[] { 1 }) { [|UseState|](i); }")]
    [InlineData("while (on) { [|UseState|](1); }")]
    [InlineData("try { [|UseState|](1); } catch { }")]
    [InlineData("switch (1) { case 1: [|UseState|](1); break; }")]
    [InlineData("Action a = () => [|UseState|](1); a();")]
    [InlineData("void F() { [|UseState|](1); } F();")]
    [InlineData("if (on) return null; [|UseState|](1);")]
    [InlineData("var l = new[] { 1 }.Select(i => <li key={i}>{[|State.UseState|](i).value}</li>);")]
    public Task Reports_hooks_that_might_not_run(string body)
    {
        body = body.Replace("[|State.UseState|]", "State.[|UseState|]");
        var count = body.Split("[|").Length - 1;
        return Harness.Expect($"Node A(bool on) {{ {body} return <p/>; }}", Enumerable.Repeat("CSX1001", count).ToArray());
    }

    [Theory]
    [InlineData("var (a, _) = UseState(0); if (a > 0) return null;")]
    [InlineData("if (UseState(true).value) { }")]
    [InlineData("foreach (var i in UseState(new[] { 1 }).value) { }")]
    [InlineData("var x = UseState(true).value ? 1 : 2;")]
    [InlineData("var t = Hooks.UseTwice(); Func<int> f = () => { return 1; }; UseState(f());")]
    public Task Accepts_hooks_that_always_run(string body) => Harness.Expect($$"""
        Node A() { {{body}} return <p/>; }
        static class Hooks { public static int UseTwice() { UseState(1); return UseState(2).value; } }
        """);

    [Fact]
    public Task Reports_hooks_outside_components_and_hooks() => Harness.Expect("""
        static class Helpers {
          static int field = [|UseState|](1).value;
          public static int Get() => field + [|UseState|](1).value;
        }
        """, "CSX1002", "CSX1002");

    [Fact]
    public Task Ignores_methods_that_only_look_like_hooks() => Harness.Expect("""
        static class Builder {
          public static int UseRouting(this int app) => app;
          public static void Useful() { }
          public static int Get() { Useful(); return 1.UseRouting(); }
        }
        """);
}
