using System.Text.RegularExpressions;
using File = System.IO.File;

namespace Fibra.Tests;

/// <summary>Builds a library with "dotnet build", because the bundling depends on targets inside the .NET SDK (spec 5.12).</summary>
public sealed class CssBuildTests : IDisposable
{
    private readonly TestProject _project = new();

    public void Dispose() => _project.Dispose();

    [Fact]
    public async Task The_bundle_has_the_names_of_the_constants_also_after_an_edit()
    {
        _project.Write("Card.module.css", ".card { top: 0 }");
        _project.Write("Pages/Home.module.css", ".home { top: 0 }");
        _project.Write("Global.css", ".global { top: 0 }");
        _project.Write("obj/Other/Stale.css", ".stale { top: 0 }");

        await BuildAsync();
        Assert.Equal([Constant("card"), "global", Constant("home")], BundledNames());

        _project.Write("Card.module.css", ".card2 { top: 0 }");
        await BuildAsync();
        Assert.Equal([Constant("card2"), "global", Constant("home")], BundledNames());
    }

    private async Task BuildAsync()
    {
        var (succeeded, output) = await _project.BuildAsync();
        Assert.True(succeeded, output);
    }

    /// <summary>Whole selectors, so that one with a scope attribute doesn't match.</summary>
    private IEnumerable<string> BundledNames() =>
        Regex.Matches(File.ReadAllText(Find("Lib.bundle.scp.css")), @"^\.(\S+) \{", RegexOptions.Multiline).Select(m => m.Groups[1].Value).Order();

    private string Constant(string name) => Directory.EnumerateFiles(_project.Folder, "*.module.css.g.cs", SearchOption.AllDirectories)
        .Select(file => Regex.Match(File.ReadAllText(file), $"\"({name}_[0-9a-z]+)\"")).Single(m => m.Success).Groups[1].Value;

    private string Find(string name) => Assert.Single(Directory.GetFiles(_project.Folder, name, SearchOption.AllDirectories));
}
