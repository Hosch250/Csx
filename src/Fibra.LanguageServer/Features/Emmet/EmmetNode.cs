namespace Fibra.LanguageServer.Features.Emmet;

/// <summary>An element of an abbreviation or, for "(…)", a group.</summary>
/// <param name="Name">Null when it's left out, as in ".card", and for a group.</param>
internal sealed record EmmetNode(string? Name, bool IsGroup, EmmetNode? Parent)
{
    public List<EmmetAttribute> Attributes { get; } = [];
    public List<string> Classes { get; } = [];
    public List<EmmetNode> Children { get; } = [];
    public string? Text { get; set; }
    /// <summary>Null without "*". Then "$" keeps counting for the element around it.</summary>
    public int? Repeat { get; set; }
}

/// <param name="Value">Null without one. With its braces, for an expression.</param>
internal sealed record EmmetAttribute(string Name, string? Value);
