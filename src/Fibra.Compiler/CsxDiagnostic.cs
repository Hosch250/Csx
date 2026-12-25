using Microsoft.CodeAnalysis.Text;

namespace Fibra.Compiler;

/// <summary>An error or, for CSX0202, a warning in a .csxm or .module.css file. The codes are listed in spec 9.5.</summary>
public sealed record CsxDiagnostic(string Id, string Message, TextSpan Span)
{
    public bool IsWarning => Id == DiagnosticIds.RawHtml;

    /// <summary>What probably belongs there instead of the text in <see cref="Span"/>. For a quick fix.</summary>
    public string? Replacement { get; init; }
}

public static class DiagnosticIds
{
    public const string UnclosedElement = "CSX0001";
    public const string MismatchedCloseTag = "CSX0002";
    public const string MalformedTag = "CSX0003";
    public const string UnclosedHole = "CSX0004";
    public const string DuplicateAttribute = "CSX0005";
    public const string BadAttribute = "CSX0006";
    public const string UnescapedCharacter = "CSX0007";
    public const string AttributeBeforeSpread = "CSX0008";
    public const string CastMarkup = "CSX0009";

    public const string UnknownAttribute = "CSX0201";
    public const string RawHtml = "CSX0202";
    public const string ScriptUrl = "CSX0203";

    public const string LowercaseComponent = "CSX0301";
    public const string NotANode = "CSX0302";
    public const string BadRefParameter = "CSX0303";
    public const string NameClash = "CSX0304";
    public const string SecondRest = "CSX0305";
    public const string BadRestType = "CSX0306";
    public const string ReservedProp = "CSX0307";
    public const string NotAllowedAtTopLevel = "CSX0308";
    public const string NotAFunction = "CSX0311";
    public const string LazyNotPublic = "CSX0312";

    public const string CssNameClash = "CSX0401";
    public const string BareCssGlobal = "CSX0402";

    public const string ContextWithoutDefault = "CSX1401";
}
