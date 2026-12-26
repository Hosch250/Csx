using System.Collections.Immutable;
using Fibra.Compiler;
using Fibra.LanguageServer.Features;
using Fibra.LanguageServer.Workspaces;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;

namespace Fibra.LanguageServer.Packages;

/// <summary>A symbol that's compiled into a DLL.</summary>
/// <param name="TypeName">Of the type that it is or is in, as in metadata: "Acme.Table`1+Row".</param>
internal sealed record PackageSymbol(string AssemblyPath, string TypeName, INamedTypeSymbol Type, ISymbol Symbol)
{
    private static readonly CSharpParseOptions ParseOptions = new(LanguageVersion.Preview);

    public PackageSymbol OfType => this with { Symbol = Type };

    /// <summary>Null for a symbol from source, and for one that isn't in a type.</summary>
    public static async Task<PackageSymbol?> FindAsync(Snapshot snapshot, ISymbol symbol, CancellationToken cancel)
    {
        symbol = ((symbol as IMethodSymbol)?.ReducedFrom ?? symbol).OriginalDefinition;
        if ((symbol as INamedTypeSymbol ?? symbol.ContainingType) is not { } type) return null;
        foreach (var project in snapshot.Solution.Projects)
        {
            if (await project.GetCompilationAsync(cancel) is not { } compilation) continue;
            if (compilation.GetMetadataReference(DeclaringAssembly(compilation, type)) is PortableExecutableReference { FilePath: { } path })
                return new(path, MetadataName(type), type, symbol);
        }
        return null;
    }

    /// <summary>The proxy for a [Lazy] component is in the app, but what it stands for is where its entry is (spec 5.11).</summary>
    private static IAssemblySymbol DeclaringAssembly(Compilation compilation, INamedTypeSymbol type)
    {
        if (!TagSymbols.HasAttribute(type, "LazyProxyAttribute")) return type.ContainingAssembly;
        var entry = compilation.GetTypesByMetadataName(InNamespace(type, $"__{type.Name}Entry")).FirstOrDefault();
        return entry?.ContainingAssembly ?? type.ContainingAssembly;
    }

    private static string MetadataName(INamedTypeSymbol type) =>
        type.ContainingType is { } outer ? $"{MetadataName(outer)}+{type.MetadataName}" : InNamespace(type, type.MetadataName);

    private static string InNamespace(INamedTypeSymbol type, string name) =>
        type.ContainingNamespace.IsGlobalNamespace ? name : $"{type.ContainingNamespace.ToDisplayString()}.{name}";

    /// <summary>Where a source file declares it, or null.</summary>
    public TextSpan? FindIn(string path, SourceText text)
    {
        if (!Snapshot.IsCsxm(path)) return FindInCode(text.ToString());
        // A file without a namespace of its own is in one that only its project knows, but so does the symbol.
        var space = Type.ContainingNamespace.IsGlobalNamespace ? "" : Type.ContainingNamespace.ToDisplayString();
        var lowered = Lowering.Lower(text.ToString(), new(path, space, ComponentIndex.Empty, Bodies.None, ParseOptions)).Text;
        return FindInCode(lowered.Text) is { } span ? lowered.ToCopiedSource(span) : null;
    }

    private TextSpan? FindInCode(string code)
    {
        var compilation = CSharpCompilation.Create("Source", [CSharpSyntaxTree.ParseText(code, ParseOptions)]);
        return compilation.GetTypeByMetadataName(TypeName) is { } type
            ? Match(type, Symbol)?.Locations.FirstOrDefault(l => l.IsInSource)?.SourceSpan : null;
    }

    /// <summary>
    /// Finds the same symbol in the type compiled from source. By name, because nothing that the source refers to is
    /// there: overloads are told apart by the names of their parameters and of the parameters' types.
    /// </summary>
    private static ISymbol? Match(INamedTypeSymbol type, ISymbol symbol)
    {
        if (symbol is INamedTypeSymbol) return type;
        if (symbol is IParameterSymbol parameter)
            return Match(type, parameter.ContainingSymbol) is { } owner ? ParametersOf(owner).FirstOrDefault(p => p.Name == parameter.Name) : null;

        var candidates = type.GetMembers(symbol.Name).Where(m => m.Kind == symbol.Kind).ToList();
        var signature = SignatureOf(symbol);
        return candidates.FirstOrDefault(c => SignatureOf(c) == signature) ?? candidates.FirstOrDefault();
    }

    private static string SignatureOf(ISymbol symbol) => string.Join(", ", ParametersOf(symbol).Select(p => $"{NameOf(p.Type)} {p.Name}"));

    private static string NameOf(ITypeSymbol type) => type switch
    {
        IArrayTypeSymbol array => $"{NameOf(array.ElementType)}[]",
        // Without knowing that "string" is a class, "string?" looks like a nullable value type.
        INamedTypeSymbol { Name: "Nullable", TypeArguments: [var inner] } => NameOf(inner),
        _ => type.Name,
    };

    private static ImmutableArray<IParameterSymbol> ParametersOf(ISymbol symbol) => symbol switch
    {
        IMethodSymbol method => method.Parameters,
        IPropertySymbol property => property.Parameters,
        _ => [],
    };
}
