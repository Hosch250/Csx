using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Csx.Compiler;

/// <summary>The MSBuild properties that the lowering depends on. Csx.Sdk.targets makes them visible to the compiler.</summary>
/// <param name="IsDesignTime">True for the builds that editors run in the background.</param>
public sealed record ProjectSettings(string RootNamespace, string Directory, bool IsDesignTime)
{
    public static ProjectSettings Read(AnalyzerConfigOptions options) => new(
        Read(options, "RootNamespace"), Read(options, "ProjectDir"),
        string.Equals(Read(options, "DesignTimeBuild"), "true", StringComparison.OrdinalIgnoreCase));

    private static string Read(AnalyzerConfigOptions options, string property) =>
        options.TryGetValue("build_property." + property, out var value) ? value : "";

    /// <summary>With forward slashes. A file from outside the project, such as a linked one, counts as at its root.</summary>
    public string RelativePath(string path)
    {
        var directory = Directory.Replace('\\', '/').TrimEnd('/') + "/";
        path = path.Replace('\\', '/');
        return path.StartsWith(directory, StringComparison.OrdinalIgnoreCase)
            ? path.Substring(directory.Length)
            : path.Substring(path.LastIndexOf('/') + 1);
    }

    /// <summary>RootNamespace plus the folder path, as Razor does it.</summary>
    public string DefaultNamespace(string path)
    {
        var parts = RelativePath(path).Split('/');
        var folders = parts.Take(parts.Length - 1).Select(ToIdentifier);
        return string.Join(".", new[] { RootNamespace }.Concat(folders).Where(part => part != ""));
    }

    private static string ToIdentifier(string folder)
    {
        var name = new string(folder.Select(c => SyntaxFacts.IsIdentifierPartCharacter(c) ? c : '_').ToArray());
        return SyntaxFacts.IsIdentifierStartCharacter(name[0]) ? name : "_" + name;
    }
}
