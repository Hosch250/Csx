using Fibra.CodeFixes;
using Fibra.LanguageServer.Features;
using Fibra.LanguageServer.Workspaces;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace Fibra.LanguageServer.Fixes;

/// <summary>The fixes that .cs files have too, moved from the lowered code to the .csxm file.</summary>
internal static class CSharpFixes
{
    private static readonly TextFixProvider[] Providers = [new AddDependencyFix(), new UseUpdaterFix(), new CallUpdateFix(), new TakeTokenFix(), new AsyncTransitionFix(), new ImmutableStateFix()];

    public static IEnumerable<TextFix> For(CheckedFile check, Diagnostic diagnostic, CancellationToken cancel) => Providers
        .Where(p => p.FixableDiagnosticIds.Contains(diagnostic.Id))
        .Select(p => p.Find(diagnostic, check.Model, cancel)).OfType<TextFix>()
        .Select(fix => ToSource(check.File, fix)).OfType<TextFix>();

    /// <summary>Null when some of what the fix changes isn't in the .csxm file.</summary>
    private static TextFix? ToSource(CsxFile file, TextFix fix)
    {
        var changes = new List<TextChange>();
        foreach (var change in fix.Changes)
        {
            if (file.Code.ToCopiedSource(change.Span) is not { } span) return null;
            changes.Add(new(span, change.NewText!));
        }
        return fix with { Changes = [.. changes] };
    }
}
