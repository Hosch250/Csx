using System.Text;
using System.Text.RegularExpressions;
using File = System.IO.File;

namespace Fibra.Tests;

/// <summary>Which changes make "dotnet build" compile again (spec 6.2). Deleting or moving a file leaves no newer timestamp behind.</summary>
public sealed class IncrementalBuildTests : IDisposable
{
    private readonly TestProject _project = new();

    public void Dispose() => _project.Dispose();

    [Fact]
    public async Task Without_a_change_it_does_not_compile()
    {
        _project.Write("Card.csxm", "Node Card() => <p/>;");
        _project.Write("Card.module.css", ".card { top: 0 }");
        await AssertCompilesAsync(true);
        await AssertCompilesAsync(false);
    }

    [Fact]
    public async Task Deleting_a_file_compiles()
    {
        _project.Write("Kept.csxm", """Node Kept() => <p title="kept"/>;""");
        _project.Write("Gone.csxm", """Node Gone() => <p title="gone"/>;""");
        _project.Write("Old.module.css", ".old { top: 0 }");
        await AssertCompilesAsync(true);
        var old = BundledName();
        Assert.True(AssemblyHas("gone") && AssemblyHas(old));

        File.Delete(PathOf("Gone.csxm"));
        await AssertCompilesAsync(true);
        Assert.True(AssemblyHas("kept") && !AssemblyHas("gone"));

        File.Delete(PathOf("Old.module.css"));
        await AssertCompilesAsync(true);
        Assert.False(AssemblyHas(old));

        // The last one, which leaves the list empty.
        File.Delete(PathOf("Kept.csxm"));
        await AssertCompilesAsync(true);
        Assert.False(AssemblyHas("kept"));
        await AssertCompilesAsync(false);
    }

    [Fact]
    public async Task Renaming_a_file_compiles()
    {
        _project.Write("Card.csxm", "Node Card() => <p/>;");
        _project.Write("Card.module.css", ".card { top: 0 }");
        await AssertCompilesAsync(true);

        File.Move(PathOf("Card.csxm"), PathOf("Panel.csxm"));
        await AssertCompilesAsync(true);

        // The unique names depend on the path, also on its casing. The constants must keep up with the bundle.
        File.Move(PathOf("Card.module.css"), PathOf("card.module.css"));
        await AssertCompilesAsync(true);
        Assert.True(AssemblyHas(BundledName()));
    }

    private async Task AssertCompilesAsync(bool expected)
    {
        var before = File.GetLastWriteTimeUtc(Assembly);
        var (succeeded, output) = await _project.BuildAsync();
        Assert.True(succeeded, output);
        Assert.Equal(expected, before != File.GetLastWriteTimeUtc(Assembly));
    }

    private string PathOf(string name) => Path.Combine(_project.Folder, name);

    private string Assembly => PathOf($"obj/{TestProject.Configuration}/net11.0/Lib.dll");

    /// <summary>Whether a string literal or constant is in the assembly, where they are UTF-16.</summary>
    private bool AssemblyHas(string text) => File.ReadAllBytes(Assembly).AsSpan().IndexOf(Encoding.Unicode.GetBytes(text)) >= 0;

    /// <summary>The unique name of the only class in the bundle.</summary>
    private string BundledName()
    {
        var bundle = Assert.Single(Directory.GetFiles(_project.Folder, "Lib.bundle.scp.css", SearchOption.AllDirectories));
        return Assert.Single(Regex.Matches(File.ReadAllText(bundle), @"^\.(\S+) \{", RegexOptions.Multiline)).Groups[1].Value;
    }
}
