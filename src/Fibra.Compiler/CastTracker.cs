using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace Fibra.Compiler;

internal enum CastKind
{
    None,
    /// <summary>"(Node)", which could also be a value in parentheses.</summary>
    Possible,
    /// <summary>"(Node?)" or "(string)", which can't be a value.</summary>
    Certain,
}

/// <summary>Follows C# tokens to find a cast in front of markup (spec 3.1).</summary>
internal sealed class CastTracker
{
    private int? _open;

    /// <summary>The parentheses that were just closed, if a cast can stand there.</summary>
    public TextSpan? Last { get; private set; }

    public void AfterMarkup() => (_open, Last) = (null, null);

    /// <param name="canStart">Whether an expression can start here. False for the "(" of a call or of "sizeof(int)".</param>
    public void Next(SyntaxToken token, int start, bool canStart)
    {
        var afterCast = Last is not null;
        Last = null;
        if (token.IsKind(SyntaxKind.OpenParenToken))
        {
            _open = canStart || afterCast ? start : null;
        }
        else if (token.IsKind(SyntaxKind.CloseParenToken))
        {
            if (_open is { } open) Last = TextSpan.FromBounds(open, start + 1);
            _open = null;
        }
    }

    /// <param name="content">What's between the parentheses.</param>
    public static CastKind Classify(string content)
    {
        var type = SyntaxFactory.ParseTypeName(content);
        // "items[0]" is parsed as an array type with a size.
        if (type.ContainsDiagnostics || type.DescendantNodesAndSelf().OfType<ArrayRankSpecifierSyntax>()
            .Any(rank => rank.Sizes.Any(size => size is not OmittedArraySizeExpressionSyntax))) return CastKind.None;
        return type.DescendantNodesAndSelf().All(node => node is IdentifierNameSyntax or QualifiedNameSyntax or AliasQualifiedNameSyntax)
            ? CastKind.Possible
            : CastKind.Certain;
    }
}
