using Csx.Compiler;
using Csx.LanguageServer.Protocol;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;

namespace Csx.LanguageServer;

/// <summary>Formats a file. Only whitespace changes, and line breaks in markup stay where the user put them.</summary>
internal static class Formatting
{
    /// <summary>The edits, or none when the file has syntax errors.</summary>
    public static async Task<List<TextEdit>> GetAsync(Snapshot snapshot, CsxFile file, FormattingOptions options, TextSpan? range, CancellationToken cancel)
    {
        if (file.Lowered.Diagnostics.Any(IsSyntaxError)) return [];
        var csharp = await CSharpFormatter.CreateAsync(snapshot.DocumentOf(file), file.Text.ToString(), options, cancel);
        var formatted = new MarkupFormatter(file.Text.ToString(), csharp).Format(file.Lowered.Syntax);

        // A mistake here must never change what the code does.
        if (WhitespaceChanges(file.Text.ToString(), formatted) is not { } changes || !HasSameMeaning(snapshot, file, formatted)) return [];
        return [.. changes.Where(change => range is null || range.Value.IntersectsWith(change.Span)).Select(change => new TextEdit(file.Text.ToRange(change.Span), change.NewText!))];
    }

    /// <summary>The ones from the parsers. Others, such as a component name that starts lowercase, don't matter here.</summary>
    private static bool IsSyntaxError(CsxDiagnostic diagnostic) =>
        !diagnostic.Id.StartsWith("CSX", StringComparison.Ordinal) || diagnostic.Id.StartsWith("CSX00", StringComparison.Ordinal);

    private static bool HasSameMeaning(Snapshot snapshot, CsxFile file, string formatted)
    {
        var project = snapshot.ProjectOf(file);
        var after = file.WithText(SourceText.From(formatted), project.OptionsFor(file.Path));
        return SyntaxFactory.AreEquivalent(
            CSharpSyntaxTree.ParseText(file.Code.Text, project.ParseOptions), CSharpSyntaxTree.ParseText(after.Code.Text, project.ParseOptions), topLevel: false);
    }

    /// <summary>One change per run of whitespace that differs. Null when something else differs too.</summary>
    private static List<TextChange>? WhitespaceChanges(string before, string after)
    {
        var changes = new List<TextChange>();
        var (i, j) = (0, 0);
        while (true)
        {
            var (start, newStart) = (i, j);
            while (i < before.Length && char.IsWhiteSpace(before[i])) i++;
            while (j < after.Length && char.IsWhiteSpace(after[j])) j++;
            if (!before.AsSpan(start, i - start).SequenceEqual(after.AsSpan(newStart, j - newStart)))
                changes.Add(new(TextSpan.FromBounds(start, i), after[newStart..j]));
            if (i == before.Length || j == after.Length) return i == before.Length && j == after.Length ? changes : null;
            if (before[i++] != after[j++]) return null;
        }
    }
}
