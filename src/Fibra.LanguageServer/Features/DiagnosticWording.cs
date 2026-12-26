using Fibra.CodeFixes;
using Fibra.Compiler;
using Fibra.LanguageServer.Workspaces;
using Microsoft.CodeAnalysis;

namespace Fibra.LanguageServer.Features;

/// <summary>Says the most common C# errors about tags in terms of the markup (spec 9.4). The code stays Roslyn's.</summary>
internal static class DiagnosticWording
{
    /// <param name="model">Of the document that the diagnostic is in.</param>
    public static string For(Diagnostic diagnostic, CsxFile file, SemanticModel model, CancellationToken cancel)
    {
        var message = diagnostic.GetMessage();
        var position = file.Code.ToSource(diagnostic.Location.SourceSpan).Start;
        if (ErrorWording.ForMarkup(diagnostic.Id, message, file.Lowered.Syntax, position) is { } better) return better;
        if (diagnostic.Id == "CS1660" && CallUpdateFix.SetterCalledWith(model.SyntaxTree.GetRoot(cancel).FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true), model, cancel) is { } setter)
            return ErrorWording.ForUpdater(setter.ToString());
        return message;
    }
}
