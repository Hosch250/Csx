namespace Fibra.Compiler;

/// <summary>The assemblies that publishing makes from an app (spec 5.11).</summary>
public static class SplitAssembly
{
    /// <summary>Tells them from other assemblies. lazy.js knows it too.</summary>
    private const string Prefix = "lazy.";

    /// <summary>What more than one component needs. No component has this name, because it starts lowercase.</summary>
    public const string Shared = Prefix + "shared";

    /// <param name="component">With its namespace.</param>
    public static string NameFor(string component) => Prefix + component;
}
