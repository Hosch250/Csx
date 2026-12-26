using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;
using File = System.IO.File;

namespace Fibra.Tests;

/// <summary>A library in a temporary folder that "dotnet build" builds, with Fibra from this repo. Tests can add other projects.</summary>
internal sealed class TestProject : IDisposable
{
    public static readonly string Configuration = typeof(TestProject).Assembly.GetCustomAttribute<AssemblyConfigurationAttribute>()!.Configuration;
    public static readonly string Source = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(ThisFile())!, "../../src"));

    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("fibra-build-");
    public string Folder => _folder.FullName;

    public TestProject()
    {
        Write("Directory.Build.targets", $"""<Project><Import Project="{Source}/Fibra.Sdk/FromSource.targets" /></Project>""");
        Write("Lib.csproj", """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>net11.0</TargetFramework>
                <ImplicitUsings>enable</ImplicitUsings>
                <EmitCompilerGeneratedFiles>true</EmitCompilerGeneratedFiles>
              </PropertyGroup>
            </Project>
            """);
    }

    public void Dispose() => _folder.Delete(recursive: true);

    private static string ThisFile([CallerFilePath] string path = "") => path;

    public void Write(string name, string text)
    {
        var path = Path.Combine(Folder, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    /// <summary>
    /// What it refers to is already built, as this test project refers to the same. The shared compiler can have the
    /// generator of another working copy loaded, so this has one of its own.
    /// </summary>
    public async Task<(bool Succeeded, string Output)> BuildAsync(string project = "Lib.csproj")
    {
        var start = new ProcessStartInfo("dotnet", ["build", project, "-c", Configuration, "-p:BuildProjectReferences=false", "-p:UseSharedCompilation=false", "-nodeReuse:false"])
        {
            WorkingDirectory = Folder, RedirectStandardOutput = true, StandardOutputEncoding = System.Text.Encoding.UTF8,
        };
        using var build = Process.Start(start)!;
        var output = await build.StandardOutput.ReadToEndAsync();
        await build.WaitForExitAsync();
        return (build.ExitCode == 0, output);
    }
}
