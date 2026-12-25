using Csx.CodeFixes;
using Csx.LanguageServer.Protocol;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace Csx.LanguageServer;

/// <summary>What the editor offers to do about an error or warning.</summary>
internal static class QuickFixes
{
    public const string Kind = "quickfix";

    public static async Task<List<CodeAction>> GetAsync(Snapshot snapshot, CsxFile file, TextSpan span, CancellationToken cancel)
    {
        var check = await Diagnostics.CheckAsync(snapshot, file, cancel);
        var actions = new List<CodeAction>();
        foreach (var problem in check.Problems)
        {
            if (!file.Text.ToSpan(problem.Shown.Range).IntersectsWith(span)) continue;
            var fixes = Find(snapshot, check, problem, cancel);
            actions.AddRange(fixes.Select(fix => new CodeAction(fix.Title, Kind, [problem.Shown], ToEdit(check, fix), IsPreferred: fixes.Count == 1)));
        }
        // A prop's type is in the lowered code several times, and so are its errors.
        return actions.DistinctBy(a => (a.Diagnostics[0], a.Title)).ToList();
    }

    private static List<TextFix> Find(Snapshot snapshot, CheckedFile check, Problem problem, CancellationToken cancel)
    {
        var project = snapshot.ProjectOf(check.File);
        if (problem.FromLowering is { } error) return MarkupFixes.For(error, check.File, project) is { } fix ? [fix] : [];
        var found = problem.FromRoslyn!;
        return found.Id switch
        {
            "CSX1201" => KeyFix.Find(check, found, cancel) is { } key ? [key] : [],
            "CS0119" => MarkupFixes.Parenthesize(check.File, project, check.File.Code.ToSource(found.Location.SourceSpan)) is { } inside ? [inside] : [],
            _ => CSharpFixes.For(check, found, cancel).ToList(),
        };
    }

    /// <param name="fix">With changes to the .csxm text.</param>
    private static WorkspaceEdit ToEdit(CheckedFile check, TextFix fix)
    {
        var changes = fix.Import is { } space ? fix.Changes.Prepend(ImportChange(check, space)) : fix.Changes;
        var edits = changes.Select(c => new TextEdit(check.File.Text.ToRange(c.Span), c.NewText!)).ToList();
        return new(new() { [Conversions.ToUri(check.File.Path)] = edits });
    }

    private static TextChange ImportChange(CheckedFile check, string space)
    {
        var line = check.File.Text.ToString().Contains("\r\n") ? "\r\n" : "\n";
        var last = ((CompilationUnitSyntax)check.Model.SyntaxTree.GetRoot()).Usings.LastOrDefault();
        return last is not null && check.File.Code.ToCopiedSource(last.Span) is { } after
            ? new(new(after.End, 0), $"{line}using {space};")
            : new(new(0, 0), $"using {space};{line}{line}");
    }
}
