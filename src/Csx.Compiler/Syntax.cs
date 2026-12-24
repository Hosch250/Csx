namespace Csx.Compiler;

/// <summary>C# with markup in it, as a sequence of <see cref="CSharpText"/> and <see cref="ElementSyntax"/>.</summary>
public sealed record CodeSyntax(IReadOnlyList<ICodePart> Parts);

public interface ICodePart;
public interface IChildSyntax;

/// <summary>C# copied through unchanged.</summary>
public sealed record CSharpText(string Text) : ICodePart;

public sealed record ElementSyntax(
    string Name, IReadOnlyList<AttributeSyntax> Attributes, IReadOnlyList<IChildSyntax> Children)
    : ICodePart, IChildSyntax
{
    /// <summary>Case decides, as in React: lowercase is HTML, anything else is a component.</summary>
    public bool IsIntrinsic => char.IsLower(Name[0]);
}

/// <summary>Text after JSX whitespace and entity rules.</summary>
public sealed record TextSyntax(string Text) : IChildSyntax;

public sealed record HoleSyntax(CodeSyntax Code) : IChildSyntax;

/// <summary><paramref name="Value"/> is null for an attribute without a value.</summary>
public sealed record AttributeSyntax(string Name, IChildSyntax? Value);

/// <summary>A syntax error. The spike stops at the first one; error recovery is phase 1.</summary>
public sealed class CsxSyntaxException(string message, int line, int column) : Exception(message)
{
    /// <summary>1-based, like <see cref="Column"/>.</summary>
    public int Line { get; } = line;
    public int Column { get; } = column;
}
