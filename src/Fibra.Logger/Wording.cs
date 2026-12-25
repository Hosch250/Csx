using System.Reflection;
using Microsoft.Build.Framework;

namespace Fibra.Logger;

/// <summary>Gets the wording from the project's own Fibra.Sdk, so that a new version of it needs no new logger.</summary>
internal sealed class Wording
{
    /// <summary>The code of the message in which Fibra.Sdk.targets says where Fibra.Compiler.dll is.</summary>
    private const string CompilerMessage = "FIBRACOMPILER";

    private delegate string? Reword(string id, string message, string source, int line, int column);

    /// <summary>By path and time. MSBuild's server keeps this from one build to the next, and the file can change in between.</summary>
    private static readonly Dictionary<(string, DateTime), Reword> Loaded = [];

    private string? _compiler;

    static Wording() => AppDomain.CurrentDomain.AssemblyResolve += (_, wanted) => FindRoslyn(new AssemblyName(wanted.Name).Name);

    public void Read(BuildMessageEventArgs message)
    {
        if (message.Code == CompilerMessage) _compiler ??= message.File;
    }

    /// <summary>The same error when there's nothing better to say.</summary>
    public BuildErrorEventArgs Improve(BuildErrorEventArgs error)
    {
        if (_compiler is null || error.File?.EndsWith(".csxm", StringComparison.OrdinalIgnoreCase) != true) return error;
        try
        {
            var path = Path.Combine(Path.GetDirectoryName(error.ProjectFile) ?? "", error.File);
            return Load(_compiler)(error.Code, error.Message ?? "", File.ReadAllText(path), error.LineNumber, error.ColumnNumber) is { } message
                ? With(error, message) : error;
        }
        // The compiler's own words are better than a build that ends because of its logger.
        catch (Exception) { return error; }
    }

    private static BuildErrorEventArgs With(BuildErrorEventArgs error, string message) =>
        new(error.Subcategory, error.Code, error.File, error.LineNumber, error.ColumnNumber, error.EndLineNumber, error.EndColumnNumber,
            message, error.HelpKeyword, error.SenderName, error.HelpLink, error.Timestamp)
        {
            BuildEventContext = error.BuildEventContext, ProjectFile = error.ProjectFile,
        };

    private static Reword Load(string compiler)
    {
        var key = (compiler, File.GetLastWriteTimeUtc(compiler));
        if (Loaded.TryGetValue(key, out var loaded)) return loaded;
        // Not LoadFrom, because the server would keep the file locked.
        var type = Assembly.Load(File.ReadAllBytes(compiler)).GetType("Fibra.Compiler.ErrorWording", throwOnError: true)!;
        return Loaded[key] = (Reword)type.GetMethod("ForBuild")!.CreateDelegate(typeof(Reword));
    }

    /// <summary>Fibra.Compiler needs Roslyn, which MSBuild has in a folder of its own.</summary>
    private static Assembly? FindRoslyn(string name)
    {
        if (!name.StartsWith("Microsoft.CodeAnalysis", StringComparison.Ordinal)) return null;
        var msbuild = Path.GetDirectoryName(typeof(ILogger).Assembly.Location)!;
        // The .NET SDK, and Visual Studio's MSBuild.exe for 32 and 64 bits.
        return new[] { "Roslyn/bincore", "Roslyn", "../Roslyn" }.Select(folder => Path.Combine(msbuild, folder, name + ".dll"))
            .Where(File.Exists).Select(Assembly.LoadFrom).FirstOrDefault();
    }
}
