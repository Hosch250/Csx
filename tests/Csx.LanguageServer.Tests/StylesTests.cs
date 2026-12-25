namespace Csx.LanguageServer.Tests;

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

    private static async Task<IEnumerable<string>> ConstantsAsync(TestWorkspace workspace) =>
        (await workspace.CompleteAsync('.')).Select(item => item.Label).Where(label => label is not ("Equals" or "ReferenceEquals")).Order();
}
