using System.Text.RegularExpressions;
using Csx.CodeFixes;
using Csx.Compiler;
using Microsoft.CodeAnalysis;

namespace Csx.LanguageServer;

/// <summary>Says the most common C# errors about tags in terms of the markup (spec 9.4). The code stays Roslyn's.</summary>
internal static partial class DiagnosticWording
{
    /// <param name="model">Of the document that the diagnostic is in.</param>
    public static string For(Diagnostic diagnostic, CsxFile file, SemanticModel model, CancellationToken cancel)
    {
        var message = diagnostic.GetMessage();
        var span = file.Code.ToSource(diagnostic.Location.SourceSpan);
        var names = QuotedName().Matches(message).Select(m => m.Groups[1].Value).ToList();

        if (file.Elements.FirstOrDefault(e => e.NameSpan == span) is { } element)
            return diagnostic.Id switch
            {
                "CS7036" => $"<{element.Name}> is missing the required prop '{names[0]}'.",
                "CS0117" when element.IsIntrinsic => $"HTML has no element '<{element.Name}>'. The name of a component starts with an uppercase letter.",
                "CS0103" => $"There's no component '{element.Name}' here. Check the name, or add a using directive for its namespace.",
                _ => message,
            };
        if (file.AttributeNamedAt(span.Start) is var (owner, attribute) && attribute.NameSpan == span)
            return diagnostic.Id switch
            {
                "CS1739" => $"<{owner.Name}> has no prop '{attribute.Name}'.",
                _ => message,
            };
        if (diagnostic.Id == "CS1660" && CallUpdateFix.SetterCalledWith(model.SyntaxTree.GetRoot(cancel).FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true), model, cancel) is { } setter)
            return $"A setter takes the new value. To pass an updater, use '{setter}.Update(…)'.";
        return message;
    }

    [GeneratedRegex("'([^']+)'")]
    private static partial Regex QuotedName();
}
