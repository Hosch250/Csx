using Fibra.LanguageServer.Workspaces;

namespace Fibra.LanguageServer.Tests;

/// <summary>Which changes on disk make the server look at the projects again.</summary>
public sealed class FileChangesTests : IDisposable
{
    // Below a hidden folder, which must not hide what is in it.
    private readonly string _root = Path.Combine(Path.GetTempPath(), ".fibra-changes-" + Guid.NewGuid().ToString("N"));

    public FileChangesTests()
    {
        foreach (var file in (string[])["App/Pages/Home.csxm", "App/obj/Debug/Home.g.cs", "App/Images/logo.svg", ".cache/copy/Old.cs"])
        {
            Directory.CreateDirectory(Path.GetDirectoryName(PathOf(file))!);
            File.WriteAllText(PathOf(file), "");
        }
    }

    private string PathOf(string name) => Path.GetFullPath(Path.Combine(_root, name));

    [Theory]
    [InlineData("App/Pages/Home.csxm", true)]
    [InlineData("App/App.csproj", true)]
    [InlineData(".editorconfig", true)]
    [InlineData("App/Home.module.css", true)]
    [InlineData("App/obj/project.assets.json", true)]
    [InlineData("App/obj/Debug/Home.g.cs", false)]
    [InlineData("App/node_modules/x/obj/project.assets.json", false)]
    [InlineData("App/site.css", false)]
    [InlineData(".cache/copy/Old.cs", false)]
    // Folders.
    [InlineData("App/Pages", true)]
    [InlineData("App/Deleted", true)]
    [InlineData("App/Images", false)]
    [InlineData("App/obj", false)]
    [InlineData(".cache", false)]
    // Outside of the editor's folders, such as a project that is referred to.
    [InlineData("../other/Lib.cs", true)]
    [InlineData("../other", false)]
    public void Matters(string name, bool matters) =>
        Assert.Equal(matters, FileChanges.Matters(PathOf(name), [_root], folder => folder == PathOf("App/Deleted")));

    public void Dispose() => Directory.Delete(_root, recursive: true);
}
