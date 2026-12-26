using Fibra.LanguageServer.Features;
using Microsoft.CodeAnalysis.Text;

namespace Fibra.LanguageServer.Tests;

public class StylesTests
{
    [Fact]
    public async Task Class_names_are_offered_and_follow_the_css_file()
    {
        var workspace = await TestWorkspace.CreateAsync(
            ("Card.csxm", "Node Card() => <p className={CardStyles.$$}/>;"), ("Card.module.css", ".Card { .is-open {} }"));
        Assert.Equal(["Card", "IsOpen"], await ConstantsAsync(workspace));

        await workspace.ChangeAsync("Card.module.css", ".Card { .is-closed {} }");
        Assert.Equal(["Card", "IsClosed"], await ConstantsAsync(workspace));
    }

    [Fact]
    public async Task A_class_that_the_css_file_lost_is_an_error()
    {
        var workspace = await TestWorkspace.CreateAsync(("Card.csxm", "Node Card() => <p className={CardStyles.Card}/>;"), ("Card.module.css", ".Card {}"));
        Assert.Empty(await workspace.DiagnosticsAsync());
        await workspace.ChangeAsync("Card.module.css", "");
        Assert.StartsWith("CS0117 'Card'", Assert.Single(await workspace.DiagnosticsAsync()));
    }

    [Theory]
    [InlineData("Node Card() => <p className={CardStyles.IsO$$pen}/>;", ".Card { &.[|is-open|] {} }\n.is-open {}")]
    [InlineData("Node Card() => <p className={$\"{CardStyles.Card} {CardStyles.Md$$Flex}\"}/>;", "/* .md\\:flex */ .Card, .[|md\\:flex|] {}")]
    [InlineData("Node Card() => <p className={Card$$Styles.Card}/>;", "[||]/* Cards */ .Card {}")]
    [InlineData("using styles = App.CardStyles;\nNode Card() => <p className={styles.Ca$$rd}/>;", ".[|Card|] {}")]
    public async Task Definition_is_in_the_css_file(string source, string css)
    {
        var workspace = await TestWorkspace.CreateAsync(("Card.csxm", source), ("Card.module.css", css), ("Other.module.css", ".Card, .is-open {}"));
        workspace.ExpectMarked(await DefinitionsAsync(workspace));
    }

    [Fact]
    public async Task Definition_follows_an_edit_of_the_css_file()
    {
        var workspace = await TestWorkspace.CreateAsync(("Card.csxm", "Node Card() => <p className={CardStyles.Ca$$rd}/>;"), ("Card.module.css", ".Card {}"));
        await workspace.ChangeAsync("Card.module.css", "p {}\n.[|Card|] {}");
        workspace.ExpectMarked(await DefinitionsAsync(workspace));
    }

    /// <summary>It would only change the uses in C#, not the CSS.</summary>
    [Fact]
    public async Task A_constant_cannot_be_renamed()
    {
        var workspace = await TestWorkspace.CreateAsync(("Card.csxm", "Node Card() => <p className={CardStyles.Ca$$rd}/>;"), ("Card.module.css", ".Card {}"));
        Assert.Null(await Rename.PrepareAsync(workspace.Snapshot, workspace.File, workspace.Caret, default));
    }

    private static async Task<IEnumerable<(string, TextSpan)>> DefinitionsAsync(TestWorkspace workspace)
    {
        var symbol = await SymbolFinding.FindAsync(workspace.Snapshot, workspace.File, workspace.Caret, default);
        return (await SymbolFinding.DefinitionsAsync(workspace.Snapshot, symbol!, default)).Select(d => (d.Path, d.Span));
    }

    private static async Task<IEnumerable<string>> ConstantsAsync(TestWorkspace workspace) =>
        (await workspace.CompleteAsync('.')).Select(item => item.Label).Where(label => label is not ("Equals" or "ReferenceEquals")).Order();
}
