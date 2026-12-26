using System.Text.Json;
using Fibra.CodeFixes;
using Fibra.LanguageServer.Features;
using Fibra.LanguageServer.Features.Usings;
using Fibra.LanguageServer.Protocol;
using Fibra.LanguageServer.Workspaces;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace Fibra.LanguageServer.Fixes;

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
            var fixes = Find(check, problem, cancel);
            // A prop's type is in the lowered code several times, and so are its errors.
            foreach (var fix in fixes.Where(fix => offered.Add((problem.Shown, fix.Title))))
                actions.Add(new(fix.Title, CodeAction.QuickFix, [JsonSerializer.SerializeToElement(problem.Shown, JsonSerializerOptions.Web)], ToEdit(file, fix)) { IsPreferred = fixes.Count == 1 });
        }
        return actions;
    }

    private static List<TextFix> Find(CheckedFile check, Problem problem, CancellationToken cancel)
    {
        if (problem.FromLowering is { } error) return MarkupFixes.For(error, check.File) is { } fix ? [fix] : [];
        var found = problem.FromRoslyn!;
        return found.Id switch
        {
            "CSX1201" => KeyFix.Find(check, found, cancel) is { } key ? [key] : [],
            _ => [.. CSharpFixes.For(check, found, cancel)],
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
