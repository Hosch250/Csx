using Microsoft.CodeAnalysis.Text;

namespace Fibra.Compiler;

/// <summary>C# with markup in it, as a sequence of <see cref="CSharpText"/> and <see cref="MarkupElement"/>.</summary>
public sealed record CodeSyntax(IReadOnlyList<ICodePart> Parts)
{
    /// <summary>Every element, outer ones before the ones inside them.</summary>
    public IEnumerable<MarkupElement> Elements => Parts.OfType<MarkupElement>().SelectMany(ElementsIn);

    private static IEnumerable<MarkupElement> ElementsIn(MarkupElement element) => element.Attributes.Select(a => a.Value)
        .Concat(element.Children)
        .SelectMany(child => child switch
        {
            MarkupElement nested => ElementsIn(nested),
            MarkupHole hole => hole.Code.Elements,
            _ => [],
        })
        .Prepend(element);
}

public interface ICodePart
{
    TextSpan Span { get; }
}

public interface IMarkupChild
{
    TextSpan Span { get; }
}

/// <summary>C# copied through unchanged.</summary>
public sealed record CSharpText(TextSpan Span) : ICodePart;

/// <summary>An element or, when <paramref name="Name"/> is empty, a fragment.</summary>
/// <param name="NameSpan">The open tag's name. For a fragment, its "&lt;".</param>
/// <param name="OpenTagEnd">Where the open tag ends, after its "&gt;" if it has one.</param>
/// <param name="CloseNameSpan">The close tag's name. Null without a close tag.</param>
/// <param name="TypeArguments">The span of "&lt;Order&gt;" in "&lt;List&lt;Order&gt; …&gt;".</param>
public sealed record MarkupElement(
    string Name, TextSpan NameSpan, TextSpan? TypeArguments,
    IReadOnlyList<MarkupAttribute> Attributes, IReadOnlyList<IMarkupChild> Children, TextSpan Span,
    int OpenTagEnd, TextSpan? CloseNameSpan)
    : ICodePart, IMarkupChild
{
    /// <summary>Case decides, as in React: lowercase is HTML, anything else is a component.</summary>
    public bool IsIntrinsic => Name.Length > 0 && char.IsLower(Name[0]);
}

/// <param name="Text">The text after JSX's whitespace and entity rules.</param>
public sealed record MarkupText(string Text, TextSpan Span) : IMarkupChild;

/// <param name="Span">Includes the braces.</param>
public sealed record MarkupHole(CodeSyntax Code, TextSpan Span) : IMarkupChild;

/// <summary>"name", "name=value" or, when <paramref name="IsSpread"/>, "{...value}".</summary>
/// <param name="Value">Null for an attribute without a value, which means true.</param>
public sealed record MarkupAttribute(string Name, TextSpan NameSpan, IMarkupChild? Value, bool IsSpread = false);
