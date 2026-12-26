using System.Text.Json;
using System.Text.RegularExpressions;
using File = System.IO.File;

namespace Fibra.Tests;

/// <summary>What an app downloads at startup, and what it loads with its [Lazy] components (spec 5.11).</summary>
public sealed class LazyBuildTests : IDisposable
{
    private readonly TestProject _project = new();
    private readonly List<string> _paths = [];

    public void Dispose() => _project.Dispose();

    /// <summary>One test for everything, because it builds seven projects.</summary>
    [Fact]
    public async Task What_only_lazy_components_need_loads_with_them()
    {
        // The libraries are named after who uses them. Each comes after those that it refers to.
        WriteLibrary("ForOne", "public static class ForOne { public static string Text => \"1\"; }", hasCss: true);
        WriteLibrary("ForBothToo", "public static class ForBothToo { public static string Text => \"2\"; }", hasCss: false);
        WriteLibrary("ForBoth", "public static class ForBoth { public static string Text => ForBothToo.Text; }", hasCss: false, "ForBothToo");
        WriteLibrary("ForAppToo", "public static class ForAppToo { public static string Text => \"3\"; }", hasCss: true);
        WriteLibrary("One", "[Lazy] public Node First() => <p>{ForOne.Text}{ForBoth.Text}{ForAppToo.Text}</p>;", hasCss: true, "ForOne", "ForBoth", "ForAppToo");
        WriteLibrary("Two", "[Lazy] public Node Second() => <p>{ForBoth.Text}</p>;", hasCss: false, "ForBoth");
        WriteApp("One", "Two", "ForAppToo");
        WriteBuildOrder();

        var (succeeded, output) = await _project.BuildAsync("All.proj");
        Assert.True(succeeded, output);

        var boot = ReadBootFile();
        var resources = boot.GetProperty("resources");
        Assert.Equal(["ForBoth.wasm", "ForBothToo.wasm", "ForOne.wasm", "One.wasm", "Two.wasm"], Names(resources.GetProperty("lazyAssembly")));
        Assert.Contains("ForAppToo.wasm", Names(resources.GetProperty("assembly")));

        Assert.Equal(["ForBoth.wasm", "ForBothToo.wasm", "ForOne.css", "ForOne.wasm", "One.css", "One.wasm"], LoadedWith(boot, "One"));
        Assert.Equal(["ForBoth.wasm", "ForBothToo.wasm", "Two.wasm"], LoadedWith(boot, "Two"));

        var styles = File.ReadAllText(Assert.Single(Directory.GetFiles(_project.Folder, "App.styles.css", SearchOption.AllDirectories)));
        Assert.Equal(["ForAppToo"], Regex.Matches(styles, @"@import '_content/(\w+)/").Select(m => m.Groups[1].Value));
    }

    private void WriteApp(params string[] references)
    {
        WriteProject("App", "Microsoft.NET.Sdk.WebAssembly", references);
        _project.Write("App/App.css", "body { top: 0 }");
        _project.Write("App/Program.cs", "Fibra.Dom.CreateRoot(\"#app\").Render(Page.Create());");
        _project.Write("App/Page.csxm", "Node Page() => <Suspense fallback={ForAppToo.Text}><First/><Second/></Suspense>;");
    }

    private void WriteLibrary(string name, string code, bool hasCss, params string[] references)
    {
        WriteProject(name, "Microsoft.NET.Sdk", references);
        _project.Write($"{name}/{name}.csxm", code);
        if (hasCss) _project.Write($"{name}/{name}.css", $".{name} {{ top: 0 }}");
    }

    private void WriteProject(string name, string sdk, string[] references)
    {
        _paths.Add($"{name}/{name}.csproj");
        _project.Write(_paths[^1], $"""
        <Project Sdk="{sdk}">
          <PropertyGroup>
            <TargetFramework>net11.0</TargetFramework>
            <ImplicitUsings>enable</ImplicitUsings>
            <Nullable>enable</Nullable>
            <RootNamespace></RootNamespace>
          </PropertyGroup>
          <ItemGroup>
            {string.Concat(references.Select(r => $"""<ProjectReference Include="../{r}/{r}.csproj" />"""))}
          </ItemGroup>
        </Project>
        """);
    }

    /// <summary>TestProject builds without what a project refers to, so as not to build Fibra again.</summary>
    private void WriteBuildOrder() => _project.Write("All.proj", $"""
        <Project DefaultTargets="Build">
          <Target Name="Restore"><MSBuild Projects="{_paths[^1]}" Targets="Restore" /></Target>
          <Target Name="Build"><MSBuild Projects="{string.Join(';', _paths)}" /></Target>
        </Project>
        """);

    /// <summary>It's in the middle of dotnet.js.</summary>
    private JsonElement ReadBootFile()
    {
        var script = Directory.GetFiles(Path.Combine(_project.Folder, "App/bin"), "dotnet.js", SearchOption.AllDirectories).Select(File.ReadAllText).Single(text => text.Contains("/*json-start*/"));
        return JsonDocument.Parse(Regex.Match(script, @"/\*json-start\*/(.*)/\*json-end\*/", RegexOptions.Singleline).Groups[1].Value).RootElement;
    }

    private static IEnumerable<string> Names(JsonElement assets) => assets.EnumerateArray().Select(a => a.GetProperty("virtualPath").GetString()!).Where(name => name.EndsWith(".wasm")).Order(StringComparer.Ordinal);

    /// <summary>The addresses of the styles have a fingerprint: "_content/One/One.jl17i8t7ka.bundle.scp.css".</summary>
    private static IEnumerable<string> LoadedWith(JsonElement boot, string assembly) =>
        boot.GetProperty("environmentVariables").GetProperty("FIBRA_LAZY_" + assembly).GetString()!.Split('|')
            .Select(file => Regex.Replace(file, @"^_content/(\w+)/.*\.css$", "$1.css")).Order(StringComparer.Ordinal);
}
