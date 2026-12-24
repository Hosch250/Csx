using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;

namespace Csx.Compiler;

/// <summary>
/// Splits a .csxm file into C# and markup (spec 6.1). This part reads the C#, with Roslyn's lexer, so strings and
/// comments that contain markup are left alone. Parser.Markup.cs reads the markup.
/// It never fails: an error is recorded, and parsing goes on with the most useful tree it can make.
/// </summary>
public sealed partial class Parser
{
    private readonly string _source;
    private readonly CSharpParseOptions _options;
    private readonly List<CsxDiagnostic> _diagnostics = [];
    private int _position;

    private Parser(string source, CSharpParseOptions options)
    {
        _source = source;
        _options = options;
    }

    public static (CodeSyntax Code, IReadOnlyList<CsxDiagnostic> Diagnostics) Parse(
        string source, CSharpParseOptions? options = null)
    {
        var parser = new Parser(source, options ?? CSharpParseOptions.Default);
        return (parser.ParseCode(holeStart: null), parser._diagnostics);
    }

    /// <summary>Reads C# to the end of the file, or past the brace that closes the hole.</summary>
    private CodeSyntax ParseCode(int? holeStart)
    {
        var inHole = holeStart is not null;
        var parts = new List<ICodePart>();
        var tracker = new ExpressionTracker(markupAllowed: inHole);
        var textStart = _position;

        while (true)
        {
            var token = NextToken();
            var tokenStart = _position + token.LeadingTrivia.FullSpan.Length;
            var closesHole = inHole && tracker.Depth == 0 && token.IsKind(SyntaxKind.CloseBraceToken);
            var closeTag = IsCloseTag(tokenStart);

            if (closesHole || token.IsKind(SyntaxKind.EndOfFileToken) || (inHole && closeTag))
            {
                // "</p" is never valid C#, so a close tag means that the hole's "}" is missing.
                if (inHole && !closesHole)
                    Report(DiagnosticIds.UnclosedHole, "This '{' is never closed.", holeStart!.Value, 1);
                AddText(parts, textStart, tokenStart);
                _position = closesHole ? tokenStart + 1 : tokenStart;
                return new(parts);
            }

            if (closeTag || (tracker.MarkupAllowed && IsMarkupStart(tokenStart)))
            {
                AddText(parts, textStart, tokenStart);
                _position = tokenStart;
                if (closeTag) SkipStrayCloseTag();
                else parts.Add(ParseElement());
                textStart = _position;
                tracker.AfterMarkup();
                continue;
            }

            _position += token.FullSpan.Length;
            tracker.Next(token);
        }
    }

    private SyntaxToken NextToken() =>
        SyntaxFactory.ParseTokens(_source, _position, initialTokenPosition: 0, _options).First();

    private static void AddText(List<ICodePart> parts, int start, int end)
    {
        if (end > start) parts.Add(new CSharpText(TextSpan.FromBounds(start, end)));
    }

    private bool IsMarkupStart(int position) =>
        At(position) == '<' && (IsNameStart(At(position + 1)) || At(position + 1) == '>');

    private bool IsCloseTag(int position) =>
        At(position) == '<' && At(position + 1) == '/' && (IsNameStart(At(position + 2)) || At(position + 2) == '>');

    private static bool IsNameStart(char c) => SyntaxFacts.IsIdentifierStartCharacter(c);

    private char Current => At(_position);
    private char At(int position) => position < _source.Length ? _source[position] : '\0';

    private bool TryTake(string text)
    {
        if (string.CompareOrdinal(_source, _position, text, 0, text.Length) != 0) return false;
        _position += text.Length;
        return true;
    }

    private void Report(string id, string message, int start, int length) =>
        _diagnostics.Add(new(id, message, new(start, Math.Min(length, _source.Length - start))));
}
