using Fibra.LanguageServer.Protocol;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace Fibra.LanguageServer.Features.Usings;

/// <summary>Adds a using directive to a file, in order if the ones there are in order.</summary>
internal static class UsingDirectives
{
    public static TextEdit Add(SourceText text, string space)
    {
        var newLine = text.ToString().Contains("\r\n") ? "\r\n" : "\n";
        var line = $"using {space};{newLine}";
        var usings = Existing(text);
        if (usings.Count == 0) return Insert(text, EndOfHeader(text), line + newLine);

        var plain = usings.Where(u => u.Alias is null && u.StaticKeyword == default && u.GlobalKeyword == default).ToList();
        var names = plain.Select(u => u.NamespaceOrType.ToString()).ToList();
        var next = names.SequenceEqual(names.Order(Comparer)) ? names.FindIndex(name => Comparer.Compare(space, name) < 0) : -1;
        if (next >= 0) return Insert(text, LineOf(text, plain[next].SpanStart).Start, line);

        // C# wants global ones first.
        if ((plain.LastOrDefault() ?? usings.LastOrDefault(u => u.GlobalKeyword != default)) is not { } last) return Insert(text, LineOf(text, usings[0].SpanStart).Start, line);
        var end = LineOf(text, last.Span.End);
        return end.EndIncludingLineBreak > end.End ? Insert(text, end.EndIncludingLineBreak, line) : Insert(text, end.End, newLine + line);
    }

    /// <summary>Roslyn can read these even though it can't read the markup after them.</summary>
    private static SyntaxList<UsingDirectiveSyntax> Existing(SourceText text)
    {
        var root = CSharpSyntaxTree.ParseText(text).GetCompilationUnitRoot();
        return root.Usings.Count > 0 ? root.Usings : root.Members.OfType<FileScopedNamespaceDeclarationSyntax>().FirstOrDefault()?.Usings ?? default;
    }

    /// <summary>After a comment about the file, such as a license. A blank line tells it from one about the first component.</summary>
    private static int EndOfHeader(SourceText text)
    {
        var header = text.Lines.TakeWhile(l => l.ToString() is var line && line.StartsWith("//", StringComparison.Ordinal) && !line.StartsWith("///", StringComparison.Ordinal)).Count();
        return header > 0 && header + 1 < text.Lines.Count && string.IsNullOrWhiteSpace(text.Lines[header].ToString()) ? text.Lines[header + 1].Start : 0;
    }

    /// <summary>"System" and what's in it come first, as Visual Studio sorts them.</summary>
    private static readonly Comparer<string> Comparer = Comparer<string>.Create((a, b) =>
        IsSystem(a) == IsSystem(b) ? string.Compare(a, b, StringComparison.OrdinalIgnoreCase) : IsSystem(a) ? -1 : 1);

    private static bool IsSystem(string space) => space == "System" || space.StartsWith("System.", StringComparison.Ordinal);

    private static TextLine LineOf(SourceText text, int position) => text.Lines.GetLineFromPosition(position);

    private static TextEdit Insert(SourceText text, int position, string inserted) => new(text.ToRange(new(position, 0)), inserted);
}
