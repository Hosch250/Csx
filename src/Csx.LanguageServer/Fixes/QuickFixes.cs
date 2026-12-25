using System.Text.Json;
using Csx.CodeFixes;
using Csx.LanguageServer.Protocol;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace Csx.LanguageServer;

/// <summary>What the editor offers to do about an error or warning. For missing using directives, there's <see cref="UsingFixes"/>.</summary>
internal static class QuickFixes
{
    public static async Task<List<CodeAction>> GetAsync(Snapshot snapshot, CsxFile file, TextSpan span, CancellationToken cancel)
    {
        var check = await Diagnostics.CheckAsync(snapshot, file, cancel);
        var actions = new List<CodeAction>();
        var offered = new HashSet<(Protocol.Diagnostic, string)>();
        foreach (var problem in check.Problems)
        {
            if (!file.Text.ToSpan(problem.Shown.Range).IntersectsWith(span)) continue;
            var fixes = Find(snapshot, check, problem, cancel);
            // A prop's type is in the lowered code several times, and so are its errors.
            foreach (var fix in fixes.Where(fix => offered.Add((problem.Shown, fix.Title))))
                actions.Add(new(fix.Title, CodeAction.QuickFix, [JsonSerializer.SerializeToElement(problem.Shown, JsonSerializerOptions.Web)], ToEdit(file, fix)) { IsPreferred = fixes.Count == 1 });
        }
        return actions;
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
    private static WorkspaceEdit ToEdit(CsxFile file, TextFix fix)
    {
        var edits = fix.Changes.Select(c => new TextEdit(file.Text.ToRange(c.Span), c.NewText!)).ToList();
        if (fix.Import is { } space) edits.Insert(0, UsingDirectives.Add(file.Text, space));
        return new(new() { [Conversions.ToUri(file.Path)] = edits });
    }
}
