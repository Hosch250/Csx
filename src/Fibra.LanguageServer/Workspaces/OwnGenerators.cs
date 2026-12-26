using System.Reflection;
using Fibra.Generator;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

// These rules are for generators that go into a package.
#pragma warning disable RS1036, RS1038, RS1041

namespace Fibra.LanguageServer.Workspaces;

/// <summary>
/// Fibra's generators, except the one that lowers .csxm files, as an analyzer file: this assembly. Roslyn makes checksums
/// of a project, for example to find the references of a method, and can only do that for files.
/// </summary>
internal sealed class OwnGenerators : IAnalyzerAssemblyLoader
{
    private static readonly Assembly Own = typeof(OwnGenerators).Assembly;
    public static readonly AnalyzerReference Reference = new AnalyzerFileReference(Own.Location, new OwnGenerators());

    public void AddDependencyLocation(string fullPath) { }
    public Assembly LoadFromPath(string fullPath) => Own;
}

[Generator]
internal sealed class Contexts : IIncrementalGenerator
{
    public void Initialize(IncrementalGeneratorInitializationContext context) => new ContextGenerator().Initialize(context);
}

[Generator]
internal sealed class LazyComponents : IIncrementalGenerator
{
    public void Initialize(IncrementalGeneratorInitializationContext context) => new LazyGenerator().Initialize(context);
}

[Generator]
internal sealed class Styles : IIncrementalGenerator
{
    public void Initialize(IncrementalGeneratorInitializationContext context) => new StylesGenerator().Initialize(context);
}
