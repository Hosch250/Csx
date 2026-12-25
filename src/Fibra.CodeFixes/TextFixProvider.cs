using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace Fibra.CodeFixes;

/// <summary>What a fix changes.</summary>
public sealed record TextFix(string Title, params TextChange[] Changes)
{
    /// <summary>A namespace that the file also needs a using directive for.</summary>
    public string? Import { get; init; }
}

/// <summary>
/// A fix that changes a few pieces of text. The language server maps them back to the .csxm file, so a fix must leave all
/// other text alone, and not format anything.
/// </summary>
public abstract class TextFixProvider : CodeFixProvider
{
    public sealed override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

    public sealed override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        if (await context.Document.GetSemanticModelAsync(context.CancellationToken).ConfigureAwait(false) is not { } model) return;
        foreach (var diagnostic in context.Diagnostics)
            if (Find(diagnostic, model, context.CancellationToken) is { } fix)
                context.RegisterCodeFix(CodeAction.Create(fix.Title, cancel => ApplyAsync(context.Document, fix, cancel), equivalenceKey: GetType().Name), diagnostic);
    }

    /// <summary>The fix, or null when there's none here.</summary>
    public TextFix? Find(Diagnostic diagnostic, SemanticModel model, CancellationToken cancel) =>
        GetFix(model.SyntaxTree.GetRoot(cancel).FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true), diagnostic, model, cancel);

    private static async Task<Document> ApplyAsync(Document document, TextFix fix, CancellationToken cancel)
    {
        var text = await document.GetTextAsync(cancel).ConfigureAwait(false);
        var changes = fix.Changes.ToList();
        if (fix.Import is { } space && await document.GetSyntaxRootAsync(cancel).ConfigureAwait(false) is CompilationUnitSyntax unit)
            changes.Add(new(new(unit.Usings.FirstOrDefault()?.SpanStart ?? unit.SpanStart, 0), $"using {space};{(text.ToString().Contains("\r\n") ? "\r\n" : "\n")}"));
        return document.WithText(text.WithChanges(changes.OrderBy(c => c.Span.Start)));
    }

    /// <param name="node">Where the diagnostic is.</param>
    protected abstract TextFix? GetFix(SyntaxNode node, Diagnostic diagnostic, SemanticModel model, CancellationToken cancel);

    /// <summary>Whether it's the C# of a .csxm file, in the language server. There, "setX(x => …)" is an updater (spec 4.1).</summary>
    private protected static bool IsLowered(SyntaxNode node) => node.SyntaxTree.FilePath.EndsWith(".csxm.g.cs", StringComparison.OrdinalIgnoreCase);

    /// <summary>The first of these names that isn't taken where the node is.</summary>
    private protected static string? FreeName(SyntaxNode node, SemanticModel model, params string[] names) => names.FirstOrDefault(name =>
        model.LookupSymbols(node.SpanStart, name: name).IsEmpty && !node.DescendantTokens().Any(t => t.IsKind(SyntaxKind.IdentifierToken) && t.ValueText == name));
}
