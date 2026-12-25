namespace Fibra.Compiler;

/// <summary>What the generator and the build task must agree on about a CSS file. Fibra.Build compiles this file too.</summary>
public static class CssFiles
{
    public const string ModuleExtension = ".module.css";

    public static bool IsModule(string path) => path.EndsWith(ModuleExtension, StringComparison.OrdinalIgnoreCase);

    /// <summary>With forward slashes. A file from outside the project, such as a linked one, counts as at its root.</summary>
    public static string RelativePath(string projectDirectory, string path)
    {
        var directory = projectDirectory.Replace('\\', '/').TrimEnd('/') + "/";
        path = path.Replace('\\', '/');
        return path.StartsWith(directory, StringComparison.OrdinalIgnoreCase)
            ? path.Substring(directory.Length)
            : path.Substring(path.LastIndexOf('/') + 1);
    }

    /// <summary>What makes a file's class names unique. The same on every machine, so that builds are reproducible.</summary>
    public static string Suffix(string assemblyName, string relativePath)
    {
        const string digits = "0123456789abcdefghijklmnopqrstuvwxyz";
        var hash = 2166136261u; // FNV-1a
        foreach (var c in assemblyName + "/" + relativePath) hash = unchecked((hash ^ c) * 16777619u);
        var suffix = new char[7];
        suffix[0] = '_';
        for (var i = 1; i < suffix.Length; i++, hash /= 36) suffix[i] = digits[(int)(hash % 36)];
        return new(suffix);
    }
}
