using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Fibra.Compiler;

/// <summary>Follows C# tokens to tell whether a "&lt;" at the current position can start markup (spec 3.1).</summary>
internal sealed class ExpressionTracker(bool markupAllowed)
{
    private enum Bracket { Paren, Square, Block, Initializer, SwitchArms }

    private readonly Stack<Bracket> _open = new();
    private SyntaxToken _previous;
    // The bracket depth of a "new" whose type and arguments we're still reading. A "{" there is an initializer.
    private int? _newDepth;
    // The bracket depths of the queries we're in. Only there is "select" a keyword.
    private readonly Stack<int> _queryDepths = new();

    public bool MarkupAllowed { get; private set; } = markupAllowed;
    public int Depth => _open.Count;

    public void AfterMarkup() => MarkupAllowed = false;

    public void Next(SyntaxToken token)
    {
        MarkupAllowed = false;
        if (StartsQuery(token)) _queryDepths.Push(_open.Count);
        switch (token.Kind())
        {
            case SyntaxKind.OpenParenToken:
                Open(Bracket.Paren);
                break;
            case SyntaxKind.OpenBracketToken:
                Open(Bracket.Square);
                break;
            case SyntaxKind.OpenBraceToken:
                Open(ClassifyBrace());
                break;
            case SyntaxKind.CloseParenToken or SyntaxKind.CloseBracketToken or SyntaxKind.CloseBraceToken:
                if (_open.Count > 0) _open.Pop();
                if (_newDepth > _open.Count) _newDepth = null;
                EndQueries(_open.Count + 1);
                break;
            case SyntaxKind.NewKeyword:
                _newDepth = _open.Count;
                break;
            case SyntaxKind.SemicolonToken:
                _newDepth = null;
                EndQueries(_open.Count);
                break;
            case SyntaxKind.EqualsToken or SyntaxKind.EqualsGreaterThanToken:
                _newDepth = null;
                MarkupAllowed = true;
                break;
            case SyntaxKind.CommaToken:
                // After a comma between switch arms comes a pattern, where "<" is a comparison.
                MarkupAllowed = !IsIn(Bracket.SwitchArms);
                break;
            case SyntaxKind.ReturnKeyword or SyntaxKind.QuestionToken or SyntaxKind.ColonToken or
                SyntaxKind.QuestionQuestionToken or SyntaxKind.QuestionQuestionEqualsToken:
                MarkupAllowed = true;
                break;
            case SyntaxKind.IdentifierToken when token.Text == "select":
                MarkupAllowed = _queryDepths.Count > 0 && _queryDepths.Peek() == _open.Count;
                break;
        }
        _previous = token;
    }

    /// <summary>Whether it's the name or the type after "from". A variable called "from" never has one of those after it.</summary>
    private bool StartsQuery(SyntaxToken token) =>
        _previous.Text == "from" && (token.IsKind(SyntaxKind.IdentifierToken) || SyntaxFacts.IsPredefinedType(token.Kind()));

    private void EndQueries(int depth)
    {
        while (_queryDepths.Count > 0 && _queryDepths.Peek() >= depth) _queryDepths.Pop();
    }

    private void Open(Bracket bracket)
    {
        _open.Push(bracket);
        MarkupAllowed = bracket is Bracket.Paren or Bracket.Square or Bracket.Initializer;
    }

    private Bracket ClassifyBrace()
    {
        if (_previous.IsKind(SyntaxKind.SwitchKeyword)) return Bracket.SwitchArms;

        var afterNew = _newDepth == _open.Count;
        if (afterNew) _newDepth = null;
        var nested = IsIn(Bracket.Initializer) && _previous.Kind() is SyntaxKind.OpenBraceToken or SyntaxKind.CommaToken;
        return afterNew || nested || _previous.IsKind(SyntaxKind.EqualsToken) || _previous.Text == "with"
            ? Bracket.Initializer
            : Bracket.Block;
    }

    private bool IsIn(Bracket bracket) => _open.Count > 0 && _open.Peek() == bracket;
}
