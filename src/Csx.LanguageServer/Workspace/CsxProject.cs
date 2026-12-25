using System.Collections.Immutable;
using Csx.Compiler;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;

namespace Csx.LanguageServer;

/// <summary>What the lowering needs to know about a project.</summary>
/// <param name="Components">Those that each file declares, by path.</param>
/// <param name="LibraryComponents">Those in referenced projects and packages.</param>
/// <param name="LazyDocument">Gets the attribute that marks a project with [Lazy] components.</param>
internal sealed record CsxProject(
    ProjectId Id, ProjectSettings Settings, CSharpParseOptions ParseOptions, DocumentId LazyDocument,
    ImmutableSortedDictionary<string, IReadOnlyList<ComponentSignature>> Components, ComponentIndex LibraryComponents)
{
    public ComponentIndex Index => new ComponentIndex(OwnComponents).Concat(LibraryComponents);
    private IEnumerable<ComponentSignature> OwnComponents => Components.Values.SelectMany(c => c);

    public SourceText LazyAssemblyCode => SourceText.From(OwnComponents.Any(c => c.IsLazy) ? Lowering.LazyAssemblyCode : "");

    public LoweringOptions OptionsFor(string path, Bodies bodies = Bodies.All) =>
        new(path, Settings.DefaultNamespace(path), Index, bodies, ParseOptions);

    public CsxProject WithFile(string path, SourceText text) =>
        this with { Components = Components.SetItem(path, Lowering.FindComponents(text.ToString(), ParseOptions)) };

    /// <summary>Whether files have to be lowered again after a change from the other project state.</summary>
    public bool HasSameIndex(CsxProject other) => Index.Equals(other.Index);
}
