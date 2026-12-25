namespace Fibra.Compiler.Tests;

public class ContextTests
{
    private const string Uses = "\nNode A() { var theme = ThemeContext.Use(); return <ThemeContext value={theme + 1}><p>{theme}</p></ThemeContext>; }";

    [Fact]
    public Task A_context_can_be_declared_next_to_its_components() =>
        Harness.Expect("public sealed partial class ThemeContext : Context<int> { public static int Default => 1; }" + Uses);

    [Theory]
    [InlineData("namespace App;\npublic sealed partial class ThemeContext : Context<int> { public static int Default => 1; }")]
    [InlineData("using C = Fibra;\nnamespace App;\npartial class ThemeContext : C.Context<int> { public static readonly int Default = 1; }")]
    public async Task A_context_can_be_declared_in_csharp(string code)
    {
        var result = await Harness.Compile(new() { ["Theme.cs"] = code, ["A.csxm"] = Uses });
        Assert.Empty(result.Diagnostics);
    }

    [Fact]
    public async Task A_context_needs_a_default()
    {
        await Harness.Expect("partial class [|ThemeContext|] : Context<int> { }", "CSX1401");
        var result = await Harness.Compile(new() { ["Theme.cs"] = "partial class ThemeContext : Context<int?> { }" });
        Assert.Equal("CSX1401", Assert.Single(result.Diagnostics).Id);
    }

    [Fact]
    public Task Use_follows_the_rules_of_hooks() => Harness.Expect("""
        partial class ThemeContext : Context<string?> { public static string? Default => null; }
        Node A(bool on) => on ? <p>{ThemeContext.[|Use|]()}</p> : null;
        """, "CSX1001");
}
