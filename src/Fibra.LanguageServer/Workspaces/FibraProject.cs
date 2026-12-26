using System.Collections.Immutable;
using Fibra.Compiler;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;

namespace Fibra.LanguageServer.Workspaces;

/// <summary>What the lowering needs to know about a project.</summary>
/// <param name="Declarations">Those of each file, by path.</param>
/// <param name="LibraryComponents">Those in referenced projects and packages.</param>
/// <param name="LazyDocument">Gets the attribute that marks a project with [Lazy] components.</param>
internal sealed record FibraProject(
    ProjectId Id, ProjectSettings Settings, CSharpParseOptions ParseOptions, DocumentId LazyDocument,
    ImmutableSortedDictionary<string, FileDeclarations> Declarations, ComponentIndex LibraryComponents)
{
    public ComponentIndex Index => new ComponentIndex(OwnComponents).Concat(LibraryComponents);
    private IEnumerable<ComponentSignature> OwnComponents => Declarations.Values.SelectMany(d => d.Components);

    public SourceText LazyAssemblyCode => SourceText.From(!Settings.SplitsLazy && OwnComponents.Any(c => c.IsLazy) ? Lowering.LazyAssemblyCode : "");

    public LoweringOptions OptionsFor(string path, Bodies bodies = Bodies.All) =>
        new(path, Settings.DefaultNamespace(path), Index, bodies, ParseOptions) { SplitsLazy = Settings.SplitsLazy };

    public FibraProject WithFile(string path, SourceText text) =>
        this with { Declarations = Declarations.SetItem(path, Lowering.FindDeclarations(text.ToString(), path, Settings.DefaultNamespace(path), ParseOptions)) };

    /// <summary>Whether files have to be lowered again after a change from the other project state.</summary>
    public bool HasSameIndex(FibraProject other) => Index.Equals(other.Index);
}
