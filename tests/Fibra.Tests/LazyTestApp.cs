using System.Text.Json;
using System.Text.RegularExpressions;
using File = System.IO.File;

namespace Fibra.Tests;

/// <summary>A browser app with libraries, and what its boot file says about the files that it loads (spec 5.11).</summary>
internal sealed class LazyTestApp : IDisposable
{
    private readonly TestProject _project = new();
    private readonly List<string> _paths = [];
    private JsonElement _boot;

    public string Folder => _project.Folder;
    public void Dispose() => _project.Dispose();
    public void Write(string name, string text) => _project.Write(name, text);

    /// <summary>Write each library after those that it refers to.</summary>
    public void WriteLibrary(string name, string code, bool hasCss, params string[] references)
    {
        WriteProject(name, "Microsoft.NET.Sdk", "", references);
        Write($"{name}/{name}.csxm", code);
        if (hasCss) Write($"{name}/{name}.css", $".{name} {{ top: 0 }}");
    }

    /// <summary>Renders "Page". Write it after the libraries.</summary>
    public void WriteApp(string properties, params string[] references)
    {
        WriteProject("App", "Microsoft.NET.Sdk.WebAssembly", properties, references);
        Write("App/Program.cs", "Fibra.Dom.CreateRoot(\"#app\").Render(Page.Create());");
    }

    private void WriteProject(string name, string sdk, string properties, string[] references)
    {
        _paths.Add($"{name}/{name}.csproj");
        Write(_paths[^1], $"""
        <Project Sdk="{sdk}">
          <PropertyGroup>
            <TargetFramework>net11.0</TargetFramework>
            <ImplicitUsings>enable</ImplicitUsings>
            <Nullable>enable</Nullable>
            <RootNamespace></RootNamespace>
            {properties}
          </PropertyGroup>
          <ItemGroup>
            {string.Concat(references.Select(r => $"""<ProjectReference Include="../{r}/{r}.csproj" />"""))}
          </ItemGroup>
        </Project>
        """);
    }

    public Task BuildAsync() => RunAsync("Build");
    public Task PublishAsync() => RunAsync("Publish");

    /// <summary>TestProject builds without what a project refers to, so as not to build Fibra again. This has the order.</summary>
    private async Task RunAsync(string target)
    {
        Write("All.proj", $"""
            <Project DefaultTargets="Build">
              <Target Name="Restore"><MSBuild Projects="{_paths[^1]}" Targets="Restore" /></Target>
              <Target Name="Build">
                <MSBuild Projects="{string.Join(';', _paths.SkipLast(1))}" />
                <MSBuild Projects="{_paths[^1]}" Targets="{target}" />
              </Target>
            </Project>
            """);
        var (succeeded, log) = await _project.BuildAsync("All.proj");
        Assert.True(succeeded, log);
        _boot = ReadBootFile(target == "Publish");
    }

    /// <summary>It's in the middle of dotnet.js.</summary>
    private JsonElement ReadBootFile(bool isPublished)
    {
        var script = Directory.GetFiles(Path.Combine(Folder, "App/bin"), "dotnet.js", SearchOption.AllDirectories)
            .Where(path => path.Contains("publish") == isPublished).Select(File.ReadAllText).Single(text => text.Contains("/*json-start*/"));
        return JsonDocument.Parse(Regex.Match(script, @"/\*json-start\*/(.*)/\*json-end\*/", RegexOptions.Singleline).Groups[1].Value).RootElement;
    }

    /// <param name="kind">"assembly" for those that load at startup, or "lazyAssembly".</param>
    public IEnumerable<string> Assemblies(string kind) => _boot.GetProperty("resources").GetProperty(kind).EnumerateArray()
        .Select(a => a.GetProperty("virtualPath").GetString()!).Where(name => name.EndsWith(".wasm")).Order(StringComparer.Ordinal);

    /// <summary>The addresses of the styles have a fingerprint: "_content/One/One.jl17i8t7ka.bundle.scp.css".</summary>
    public IEnumerable<string> LoadedWith(string assembly) =>
        _boot.GetProperty("environmentVariables").GetProperty("FIBRA_LAZY_" + assembly).GetString()!.Split('|')
            .Select(file => Regex.Replace(file, @"^_content/(\w+)/.*\.css$", "$1.css")).Order(StringComparer.Ordinal);
}
