using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace Fibra.Compiler;

/// <summary>
/// The C# of a file, parsed without its "namespace X;". Below that line, Roslyn doesn't expect functions outside of types:
/// it takes the "}" of a class before one for a mistake, and reads the function as a member of the class.
/// </summary>
/// <param name="Root">Has a comment of the same length in the line's place, so positions stay right.</param>
/// <param name="Namespace">The line that was taken out. Null if there's none, or it has errors that Roslyn should report.</param>
public sealed record TopLevelCode(CompilationUnitSyntax Root, FileScopedNamespaceDeclarationSyntax? Namespace)
{
    public static TopLevelCode Parse(string code, CSharpParseOptions? options, CancellationToken cancel = default)
    {
        var root = ParseRoot(code, options, cancel);
        if (root.Members.FirstOrDefault() is not FileScopedNamespaceDeclarationSyntax declared || !IsComplete(declared)) return new(root, null);

        var line = LineOf(declared);
        var hidden = ParseRoot(code.Remove(line.Start, line.Length).Insert(line.Start, StandInFor(declared)), options, cancel);
        // A second namespace is an error, which Roslyn reports only if it sees both.
        return hidden.Members.OfType<BaseNamespaceDeclarationSyntax>().Any() ? new(root, null) : new(hidden, declared);
    }

    /// <summary>The comment in the namespace's place.</summary>
    public static string StandInFor(FileScopedNamespaceDeclarationSyntax declared) => $"/*{new string(' ', LineOf(declared).Length - 4)}*/";

    /// <summary>From "namespace" to its semicolon.</summary>
    public static TextSpan LineOf(FileScopedNamespaceDeclarationSyntax declared) =>
        TextSpan.FromBounds(declared.NamespaceKeyword.SpanStart, declared.SemicolonToken.Span.End);

    private static bool IsComplete(FileScopedNamespaceDeclarationSyntax declared) =>
        declared.AttributeLists.Count == 0 && declared.Modifiers.Count == 0
        && !declared.NamespaceKeyword.ContainsDiagnostics && !declared.Name.ContainsDiagnostics
        && !declared.SemicolonToken.ContainsDiagnostics && !declared.SemicolonToken.IsMissing;

    private static CompilationUnitSyntax ParseRoot(string code, CSharpParseOptions? options, CancellationToken cancel) =>
        CSharpSyntaxTree.ParseText(code, options, cancellationToken: cancel).GetCompilationUnitRoot(cancel);
}
