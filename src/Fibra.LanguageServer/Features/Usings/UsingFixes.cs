using System.Text.Json;
using Fibra.LanguageServer.Protocol;
using Fibra.LanguageServer.Workspaces;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Fibra.LanguageServer.Features.Usings;

/// <summary>The quick fix "using X;" for a name that isn't found.</summary>
internal static class UsingFixes
{
    private const string NameNotFound = "CS0103", TypeNotFound = "CS0246", MemberNotFound = "CS1061";

    /// <param name="errors">What the editor has at the caret. The one that a fix is for goes back with it.</param>
    public static async Task<List<CodeAction>> GetAsync(Snapshot snapshot, CsxFile file, IEnumerable<JsonElement> errors, CancellationToken cancel)
    {
        var fixes = new List<CodeAction>();
        if (await snapshot.DocumentOf(file).GetSemanticModelAsync(cancel) is not { } model) return fixes;
        foreach (var error in errors)
        {
            if (CodeOf(error) is not { } code || error.GetProperty("range").Deserialize<Protocol.Range>(JsonSerializerOptions.Web) is not { } range) continue;
            var spaces = NamespacesFor(model, file, code, file.Text.ToOffset(range.Start)).Distinct().Order(StringComparer.Ordinal).ToList();
            foreach (var space in spaces.Where(space => fixes.All(f => f.Title != Title(space))))
                fixes.Add(new(Title(space), CodeAction.QuickFix, [error], new(new() { [Conversions.ToUri(file.Path)] = [UsingDirectives.Add(file.Text, space)] }))
                {
                    IsPreferred = spaces.Count == 1,
                });
        }
        return fixes;
    }

    private static string Title(string space) => $"using {space};";

    /// <summary>Null for errors from others, whose codes can be numbers or objects.</summary>
    private static string? CodeOf(JsonElement error) =>
        error.TryGetProperty("code", out var code) && code.ValueKind == JsonValueKind.String ? code.GetString() : null;

    private static IEnumerable<string> NamespacesFor(SemanticModel model, CsxFile file, string code, int position)
    {
        var name = file.Text.ToString(Rename.NameAt(file.Text, position));
        if (name == "" || code is not (NameNotFound or TypeNotFound or MemberNotFound) || file.ToCode(position) is not { } inCode) return [];
        var node = model.SyntaxTree.GetRoot().FindToken(inCode).Parent;
        if (code == MemberNotFound) return WithExtension(model, inCode, node, name);

        var isTag = file.ElementNamedAt(position) is not null;
        var arity = (node as GenericNameSyntax)?.Arity ?? 0;
        return Named(model.Compilation, node?.Parent is AttributeSyntax ? [name, name + "Attribute"] : [name])
            .Where(type => (isTag ? RelatedSymbols.IsComponent(type) : type.Arity == arity) && Imports.IsMissing(model, inCode, type))
            .Select(type => type.ContainingNamespace.ToDisplayString());
    }

    private static IEnumerable<INamedTypeSymbol> Named(Compilation compilation, string[] names) =>
        Imports.Namespaces(compilation).SelectMany(space => names.SelectMany(name => space.GetTypeMembers(name)));

    /// <summary>The namespaces with an extension method of this name for the value before the dot.</summary>
    private static IEnumerable<string> WithExtension(SemanticModel model, int position, SyntaxNode? node, string name)
    {
        if (node?.Parent is not MemberAccessExpressionSyntax access || model.GetTypeInfo(access.Expression).Type is not { } receiver) return [];
        return Imports.Namespaces(model.Compilation).Where(space => space.GetTypeMembers()
            .Where(type => type.MightContainExtensionMethods && Imports.IsMissing(model, position, type))
            .SelectMany(type => type.GetMembers(name).OfType<IMethodSymbol>())
            .Any(method => method.IsExtensionMethod && model.IsAccessible(position, method) && method.ReduceExtensionMethod(receiver) is not null))
            .Select(space => space.ToDisplayString());
    }
}
