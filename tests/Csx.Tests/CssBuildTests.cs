using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using File = System.IO.File;

namespace Csx.Tests;

/// <summary>Builds a library with "dotnet build", because the bundling depends on targets inside the .NET SDK (spec 5.12).</summary>
public sealed class CssBuildTests : IDisposable
{
    private static readonly string Configuration = typeof(CssBuildTests).Assembly.GetCustomAttribute<AssemblyConfigurationAttribute>()!.Configuration;

    private readonly DirectoryInfo _project = Directory.CreateTempSubdirectory("csx-css-");

    public void Dispose() => _project.Delete(recursive: true);

    [Fact]
    public async Task The_bundle_has_the_names_of_the_constants_also_after_an_edit()
    {
        var targets = Path.Combine(Path.GetDirectoryName(ThisFile())!, "../../src/Csx.Sdk/FromSource.targets");
        Write("Directory.Build.targets", $"""<Project><Import Project="{Path.GetFullPath(targets)}" /></Project>""");
        Write("Lib.csproj", """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>net11.0</TargetFramework>
                <ImplicitUsings>enable</ImplicitUsings>
                <EmitCompilerGeneratedFiles>true</EmitCompilerGeneratedFiles>
              </PropertyGroup>
            </Project>
            """);
        Write("Card.module.css", ".card { top: 0 }");
        Write("Pages/Home.module.css", ".home { top: 0 }");
        Write("Global.css", ".global { top: 0 }");
        Write("obj/Other/Stale.css", ".stale { top: 0 }");

        await BuildAsync();
        Assert.Equal([Constant("card"), "global", Constant("home")], BundledNames());

        Write("Card.module.css", ".card2 { top: 0 }");
        await BuildAsync();
        Assert.Equal([Constant("card2"), "global", Constant("home")], BundledNames());
    }

    private static string ThisFile([CallerFilePath] string path = "") => path;

    private void Write(string name, string text)
    {
        var path = Path.Combine(_project.FullName, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    /// <summary>
    /// What it refers to is already built, as this test project refers to the same. The shared compiler can have the
    /// generator of another working copy loaded, so this has one of its own.
    /// </summary>
    private async Task BuildAsync()
    {
        var start = new ProcessStartInfo("dotnet", ["build", "-c", Configuration, "-p:BuildProjectReferences=false", "-p:UseSharedCompilation=false", "-nodeReuse:false"])
        {
            WorkingDirectory = _project.FullName, RedirectStandardOutput = true,
        };
        using var build = Process.Start(start)!;
        var output = await build.StandardOutput.ReadToEndAsync();
        await build.WaitForExitAsync();
        Assert.True(build.ExitCode == 0, output);
    }

    /// <summary>Whole selectors, so that one with a scope attribute doesn't match.</summary>
    private IEnumerable<string> BundledNames() =>
        Regex.Matches(File.ReadAllText(Find("Lib.bundle.scp.css")), @"^\.(\S+) \{", RegexOptions.Multiline).Select(m => m.Groups[1].Value).Order();

    private string Constant(string name) => Directory.EnumerateFiles(_project.FullName, "*.module.css.g.cs", SearchOption.AllDirectories)
        .Select(file => Regex.Match(File.ReadAllText(file), $"\"({name}_[0-9a-z]+)\"")).Single(m => m.Success).Groups[1].Value;

    private string Find(string name) => Assert.Single(Directory.GetFiles(_project.FullName, name, SearchOption.AllDirectories));
}
