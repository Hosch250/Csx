using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace Fibra.Compiler;

/// <summary>
/// Says the most common C# errors in terms of the markup, for the editor and the command line (spec 9.4). Each method
/// returns null to keep Roslyn's message.
/// </summary>
public static class ErrorWording
{
    /// <summary>For an error at the name of a tag or an attribute.</summary>
    /// <param name="position">Where the error starts in the .csxm file. Its end is sometimes that of a generated token.</param>
    public static string? ForMarkup(string id, string message, CodeSyntax syntax, int position)
    {
        var named = Regex.Match(message, "'([^']+)'").Groups[1].Value;
        foreach (var element in syntax.Elements)
        {
            if (element.Name != "" && element.NameSpan.Start == position) return ForTag(id, element, named, message);
            if (id == "CS1739" && element.Attributes.FirstOrDefault(a => !a.IsSpread && a.NameSpan.Start == position) is { } attribute)
                return $"<{element.Name}> has no prop '{attribute.Name}'.";
        }
        return null;
    }

    private static string? ForTag(string id, MarkupElement element, string named, string message) => id switch
    {
        // The second one is for a tag with a spread.
        "CS1739" or "CS0117" when !element.IsIntrinsic && message.Contains("'children'") => $"<{element.Name}> takes no children.",
        "CS7036" when named != "" => $"<{element.Name}> is missing the required prop '{named}'.",
        "CS0117" when element.IsIntrinsic => $"HTML has no element '<{element.Name}>'. The name of a component starts with an uppercase letter.",
        // In <Acme.Card>, it can be Acme that doesn't exist.
        "CS0103" when named == element.Name => $"There's no component '{element.Name}' here. Check the name, or add a using directive for its namespace.",
        _ => null,
    };

    public static string ForUpdater(string setter) => $"A setter takes the new value. To pass an updater, use '{setter}.Update(…)'.";

    /// <summary>For an error in the output of a build. Fibra.Logger calls this by name, also from older versions of itself.</summary>
    /// <param name="line">From 1, like <paramref name="column"/>.</param>
    public static string? ForBuild(string id, string message, string source, int line, int column)
    {
        if (id is not ("CS7036" or "CS0117" or "CS0103" or "CS1739" or "CS1660")) return null;
        var position = SourceText.From(source).Lines[line - 1].Start + column - 1;
        var options = new CSharpParseOptions(LanguageVersion.Preview);
        if (id != "CS1660") return ForMarkup(id, message, Parser.Parse(source, options).Item1, position);
        var code = Lowering.Lower(source, new("", "", ComponentIndex.Empty, ParseOptions: options)).Text;
        return SetterPropCalledAt(code, position) is { } setter ? ForUpdater(setter) : null;
    }

    /// <summary>
    /// The prop of type Setter that is called with the lambda here. There are no types to ask without a compilation, so
    /// this only finds setters whose declaration is in the component.
    /// </summary>
    private static string? SetterPropCalledAt(MappedText code, int position)
    {
        var root = CSharpSyntaxTree.ParseText(code.Text, new CSharpParseOptions(LanguageVersion.Preview)).GetRoot();
        foreach (var place in code.FromSource(position))
        {
            if (root.FindToken(place).Parent?.FirstAncestorOrSelf<AnonymousFunctionExpressionSyntax>() is not
                { Parent: ArgumentSyntax { Parent: ArgumentListSyntax { Arguments.Count: 1, Parent: InvocationExpressionSyntax { Expression: IdentifierNameSyntax setter } } } } lambda) continue;
            var name = setter.Identifier.ValueText;
            if (lambda.Ancestors().OfType<BaseMethodDeclarationSyntax>().SelectMany(m => m.ParameterList.Parameters)
                .Any(p => p.Identifier.ValueText == name && IsSetter(p.Type))) return name;
        }
        return null;
    }

    private static bool IsSetter(TypeSyntax? type) => type switch
    {
        QualifiedNameSyntax qualified => IsSetter(qualified.Right),
        GenericNameSyntax generic => generic.Identifier.ValueText == "Setter",
        _ => false,
    };
}
