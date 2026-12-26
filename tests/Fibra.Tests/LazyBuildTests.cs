using System.Text.RegularExpressions;
using File = System.IO.File;

namespace Fibra.Tests;

/// <summary>What an app downloads at startup, and what it loads with its [Lazy] components (spec 5.11).</summary>
public sealed class LazyBuildTests : IDisposable
{
    private readonly LazyTestApp _app = new();

    public void Dispose() => _app.Dispose();

    /// <summary>One test for everything, because it builds seven projects.</summary>
    [Fact]
    public async Task What_only_lazy_components_need_loads_with_them()
    {
        // The libraries are named after who uses them. Each comes after those that it refers to.
        _app.WriteLibrary("ForOne", "public static class ForOne { public static string Text => \"1\"; }", hasCss: true);
        _app.WriteLibrary("ForBothToo", "public static class ForBothToo { public static string Text => \"2\"; }", hasCss: false);
        _app.WriteLibrary("ForBoth", "public static class ForBoth { public static string Text => ForBothToo.Text; }", hasCss: false, "ForBothToo");
        _app.WriteLibrary("ForAppToo", "public static class ForAppToo { public static string Text => \"3\"; }", hasCss: true);
        _app.WriteLibrary("One", "[Lazy] public Node First() => <p>{ForOne.Text}{ForBoth.Text}{ForAppToo.Text}</p>;", hasCss: true, "ForOne", "ForBoth", "ForAppToo");
        _app.WriteLibrary("Two", "[Lazy] public Node Second() => <p>{ForBoth.Text}</p>;", hasCss: false, "ForBoth");
        WriteApp("One", "Two", "ForAppToo");
        await _app.BuildAsync();

        Assert.Equal(["ForBoth.wasm", "ForBothToo.wasm", "ForOne.wasm", "One.wasm", "Two.wasm"], _app.Assemblies("lazyAssembly"));
        Assert.Contains("ForAppToo.wasm", _app.Assemblies("assembly"));

        Assert.Equal(["ForBoth.wasm", "ForBothToo.wasm", "ForOne.css", "ForOne.wasm", "One.css", "One.wasm"], _app.LoadedWith("One"));
        Assert.Equal(["ForBoth.wasm", "ForBothToo.wasm", "Two.wasm"], _app.LoadedWith("Two"));

        var styles = File.ReadAllText(Assert.Single(Directory.GetFiles(_app.Folder, "App.styles.css", SearchOption.AllDirectories)));
        Assert.Equal(["ForAppToo"], Regex.Matches(styles, @"@import '_content/(\w+)/").Select(m => m.Groups[1].Value));
    }

    private void WriteApp(params string[] references)
    {
        _app.WriteApp("", references);
        _app.Write("App/App.css", "body { top: 0 }");
        _app.Write("App/Page.csxm", "Node Page() => <Suspense fallback={ForAppToo.Text}><First/><Second/></Suspense>;");
    }
}
