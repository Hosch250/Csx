using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Csx.Compiler;

/// <summary>Follows C# tokens to tell whether a "&lt;" at the current position can start markup (spec 3.1).</summary>
internal sealed class ExpressionTracker(bool markupAllowed)
{
    private enum Bracket { Paren, Square, Block, Initializer, SwitchArms }

    private readonly Stack<Bracket> _open = new();
    private SyntaxToken _previous;
    // The bracket depth of a "new" whose type and arguments we're still reading. A "{" there is an initializer.
    private int? _newDepth;

    public bool MarkupAllowed { get; private set; } = markupAllowed;
    public int Depth => _open.Count;

    public void AfterMarkup() => MarkupAllowed = false;

    public void Next(SyntaxToken token)
    {
        MarkupAllowed = false;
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
                break;
            case SyntaxKind.NewKeyword:
                _newDepth = _open.Count;
                break;
            case SyntaxKind.SemicolonToken:
                _newDepth = null;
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
        }
        _previous = token;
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
