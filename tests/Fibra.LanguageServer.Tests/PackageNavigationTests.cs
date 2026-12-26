using System.Security.Cryptography;
using System.Text;
using Fibra.LanguageServer.Packages;

namespace Fibra.LanguageServer.Tests;

public class PackageNavigationTests
{
    private static async Task ExpectDefinition(string app, string name, string marked)
    {
        using var package = new TestPackage(withPdb: true, (name, marked));
        await package.ExpectAsync(name, app);
    }

    [Theory]
    [InlineData("<Acme.Ca$$rd title=\"x\"/>", "/// <summary>A card.</summary>\npublic Node [|Card|](string title) => <p>{title}</p>;")]
    [InlineData("<Acme.Card ti$$tle=\"x\"/>", "public Node Card(string [|title|]) => <p>{title}</p>;")]
    [InlineData("<Acme.Card si$$ze={2}/>", "public Node Card(int [|size|] = 1) => <p>{size}</p>;")]
    [InlineData("<Acme.Ta$$ble item={5}/>", "public Node [|Table|]<T>(T item) => <p/>;")]
    [InlineData("<Acme.Table it$$em={5}/>", "public Node Table<T>(T [|item|]) => <p/>;")]
    [InlineData("<Acme.Pa$$ge id={1}/>", "[Lazy] public Node [|Page|](int id) => <p/>;")]
    [InlineData("<Acme.Page i$$d={1}/>", "[Lazy] public Node Page(int [|id|]) => <p/>;")]
    [InlineData("<p title={$\"{Acme.Ki$$nd.Big}\"}/>", "public enum [|Kind|] { Big }\npublic Node Card(Kind kind) => <p/>;")]
    [InlineData("<p title={$\"{Acme.Kind.Bi$$g}\"}/>", "public enum Kind { [|Big|] }\npublic Node Card(Kind kind) => <p/>;")]
    public Task Csxm(string markup, string marked) => ExpectDefinition($"Node A() => {markup};", "Card.csxm", marked);

    [Theory]
    [InlineData("Tools.Add$$(1, 2)", "public static int Add(int a) => a; public static int [|Add|](int a, int b) => a + b;")]
    [InlineData("Tools.Show$$(\"a\")", "public static int Show(int[] a) => 0; public static int Show(char a) => 1; public static int [|Show|](string? a) => 2;")]
    [InlineData("Tools.Show$$([1])", "public static int Show(int a) => 1; public static int [|Show|](params int[] a) => 0;")]
    [InlineData("1.Twi$$ce()", "public static int [|Twice|](this int n) => n * 2;")]
    [InlineData("new Tools.Inner().Val$$ue", "public class Inner { public int [|Value|] => 1; }")]
    [InlineData("new Tools.In$$ner().Value", "public class [|Inner|] { public int Value { get; } }")]
    public Task CSharp(string code, string members) =>
        ExpectDefinition($"using Acme;\nNode A() => <p>{{{code}}}</p>;", "Tools.cs", $"namespace Acme;\npublic static class Tools {{ {members} }}");

    /// <summary>Names are the same in all of them, and only one declares the type.</summary>
    [Fact]
    public async Task Files_with_the_same_name()
    {
        using var package = new TestPackage(withPdb: true,
            ("One.csxm", "public Node Card() => <p/>;"), ("Two.csxm", "public Node [|Table|]() => <p/>;"));
        await package.ExpectAsync("Two.csxm", "Node A() => <Acme.Ta$$ble/>;");
    }

    [Theory]
    [InlineData("<Acme.Ca$$rd title=\"x\"/>", "Card")]
    [InlineData("<Acme.Card ti$$tle=\"x\"/>", "title")]
    public async Task Decompiled_without_a_pdb(string markup, string name)
    {
        using var package = new TestPackage(withPdb: false, ("Card.csxm", "public Node Card(string title) => <p>{title}</p>;"));
        var found = await package.FindFromAsync($"Node A() => {markup};");
        Assert.Equal(("Acme.Card.cs", name), (Path.GetFileName(found!.Path), found.Name));
        Assert.StartsWith("// Decompiled from Acme.dll", found.Text.ToString());
    }

    [Theory]
    [InlineData("C:\\repo\\src\\My File.cs", "https://host/abc/src/My%20File.cs")]
    [InlineData("C:\\repo\\lib\\A.cs", "https://other/A.cs")]
    [InlineData("C:\\repo\\One.cs", "https://host/one")]
    [InlineData("D:\\A.cs", null)]
    public void Source_link_urls(string path, string? url) => Assert.Equal(url, SourceLink.FindUrl(
        """{"documents":{"C:\\repo\\*":"https://host/abc/*","C:\\repo\\lib\\*":"https://other/*","C:\\repo\\One.cs":"https://host/one"}}"""u8.ToArray(), path));

    [Theory]
    [InlineData("a\r\nb", "a\nb", true)]
    [InlineData("a\nb", "a\r\nb", true)]
    [InlineData("é\r\nb", "é\nb", true)]
    [InlineData("a\nb", "a\nc", false)]
    public void Content_must_be_what_the_package_was_built_from(string built, string downloaded, bool isMatch)
    {
        var sha256 = new Guid("8829D00F-11B8-4213-878B-770E8597AC16");
        var document = new SourceDocument("A.cs", SHA256.HashData(Encoding.UTF8.GetBytes(built)), sha256, null, null);
        Assert.Equal(isMatch ? built : null, SourceFiles.Matching(document, Encoding.UTF8.GetBytes(downloaded)) is { } content ? Encoding.UTF8.GetString(content) : null);
    }
}
