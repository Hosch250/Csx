namespace Fibra.Tests;

/// <summary>Publishing an app with FibraExperimentalSplitting (spec 5.11).</summary>
public sealed class SplitBuildTests : IDisposable
{
    private readonly LazyTestApp _app = new();

    public void Dispose() => _app.Dispose();

    /// <summary>
    /// One test for everything, because publishing is slow. "Manual" is a lazy library, and shares "ForLazy" with the app's
    /// own lazy components.
    /// </summary>
    [Fact]
    public async Task Publishing_takes_lazy_components_out_of_the_app()
    {
        WriteLibrary("ForLazy");
        WriteLibrary("ForFirst");
        WriteLibrary("ForAppToo");
        _app.WriteLibrary("Manual", "[Lazy] public Node Manual() => <p>{ForLazy.Text}</p>;", hasCss: true, "ForLazy");
        _app.WriteApp("<PublishTrimmed>true</PublishTrimmed><FibraExperimentalSplitting>true</FibraExperimentalSplitting>", "ForLazy", "ForFirst", "ForAppToo", "Manual");
        _app.Write("App/Page.csxm", """
            Node Page() => <Suspense fallback={ForAppToo.Text}><First/><Second/><Manual/></Suspense>;
            [Lazy] Node First() => <p>{ForLazy.Text}{ForFirst.Text}{ForAppToo.Text}{Both.Text}</p>;
            [Lazy] Node Second() => <p>{ForLazy.Text}{Both.Text}</p>;
            static class Both { public static string Text { get; } = DateTime.Now.ToString(); }
            """);

        await _app.PublishAsync();

        Assert.Equal(["ForFirst.wasm", "ForLazy.wasm", "Manual.wasm", "lazy.First.wasm", "lazy.Second.wasm", "lazy.shared.wasm"], _app.Assemblies("lazyAssembly"));
        Assert.Subset(_app.Assemblies("assembly").ToHashSet(), new HashSet<string> { "App.wasm", "ForAppToo.wasm" });
        Assert.Equal(["ForFirst.wasm", "ForLazy.wasm", "lazy.First.wasm", "lazy.shared.wasm"], _app.LoadedWith("lazy.First"));
        Assert.Equal(["ForLazy.wasm", "lazy.Second.wasm", "lazy.shared.wasm"], _app.LoadedWith("lazy.Second"));
        Assert.Equal(["ForLazy.wasm", "Manual.css", "Manual.wasm"], _app.LoadedWith("Manual"));
    }

    /// <summary>The text isn't a constant, because trimming would put that into the app and remove the library.</summary>
    private void WriteLibrary(string name) =>
        _app.WriteLibrary(name, $"public static class {name} {{ public static string Text {{ get; }} = DateTime.Now.ToString(); }}", hasCss: false);
}
