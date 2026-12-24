using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace Csx.Compiler;

/// <summary>Replaces markup with the C# calls of spec 6.4.</summary>
internal sealed class MarkupLowering(string source, ComponentIndex components, List<CsxDiagnostic> diagnostics)
{
    public MappedText Lower(CodeSyntax code)
    {
        var output = new MappedText.Builder(source);
        foreach (var part in code.Parts)
        {
            if (part is MarkupElement element) LowerElement(output, element);
            else output.AddSource(part.Span);
        }
        return output.Build();
    }

    private void LowerElement(MappedText.Builder output, MarkupElement element)
    {
        if (element.IsIntrinsic) LowerIntrinsic(output, element);
        else LowerComponent(output, element);
    }

    private void LowerIntrinsic(MappedText.Builder output, MarkupElement element)
    {
        output.Add("global::Csx.Html." + EscapePrefix(element.Name)).AddSource(element.NameSpan).Add("(");
        if (element.Attributes.Count == 0) output.Add("null");
        else AddIntrinsicProps(output, element.Attributes);
        foreach (var child in element.Children)
        {
            output.Add(", ");
            LowerChild(output, child);
        }
        output.Add(")");
    }

    private void LowerComponent(MappedText.Builder output, MarkupElement element)
    {
        if (element.Name == "") output.Add("global::Csx.Fragment");
        else output.AddSource(element.NameSpan);

        var spread = element.Attributes.FirstOrDefault(a => a.IsSpread);
        // Roslyn reports a missing prop at the method name, so that belongs at the tag's name.
        output.Add(".").AddFor(element.NameSpan, spread is null ? "Create" : "CreateFrom");
        if (element.TypeArguments is { } typeArguments) output.AddSource(typeArguments);
        output.Add("(");
        if (spread is null) AddArguments(output, element);
        else AddSpreadArguments(output, element, spread);
        output.Add(")");
    }

    private void AddArguments(MappedText.Builder output, MarkupElement element)
    {
        var signature = components.Find(element.Name);
        var rest = element.Attributes.Where(a => IsRest(a, signature)).ToList();
        var separator = "";
        foreach (var attribute in element.Attributes.Except(rest))
        {
            if (attribute.Name.Contains("-"))
            {
                Report(DiagnosticIds.BadAttribute, $"'{attribute.Name}' needs an HTML element, or a component with a [Rest] parameter for one.", attribute.NameSpan);
                continue;
            }
            AddName(output.Add(separator), attribute).Add(": ").Add(LowerValue(attribute));
            separator = ", ";
        }
        if (rest.Count > 0)
        {
            output.Add($"{separator}{signature!.RestName}: ");
            if (signature.Rest == RestKind.Intrinsic) AddIntrinsicProps(output, rest);
            else AddInitializer(output.Add("new() "), rest);
            separator = ", ";
        }
        AddChildrenOf(output, element, separator, ": ");
    }

    private static bool IsRest(MarkupAttribute attribute, ComponentSignature? signature) =>
        signature is not null && attribute.Name != "key" && !signature.Props.Contains(attribute.Name)
        && (signature.Rest == RestKind.Intrinsic || !attribute.Name.Contains("-"));

    /// <summary>"{...p}" lowers to CreateFrom(p with { the attributes after it }).</summary>
    private void AddSpreadArguments(MappedText.Builder output, MarkupElement element, MarkupAttribute spread)
    {
        var attributes = element.Attributes.Where(a => a != spread).ToList();
        foreach (var attribute in attributes.Where(a => a.Name != "key" && a.NameSpan.Start < spread.NameSpan.Start || a.IsSpread))
            Report(DiagnosticIds.AttributeBeforeSpread, "On a component, one spread is supported, and it must come before the other attributes.", attribute.NameSpan);

        AddWithOperand(output, LowerValue(spread));
        var overrides = attributes.Where(a => a.Name != "key" && !a.IsSpread).ToList();
        if (overrides.Count > 0 || element.Children.Count > 0)
            AddInitializer(output.Add(" with "), overrides, element);
        if (attributes.FirstOrDefault(a => a.Name == "key") is { } key) output.Add(", key: ").Add(LowerValue(key));
    }

    /// <summary>Parenthesizes only what needs it: C# would read "(p) with" as a cast.</summary>
    private static void AddWithOperand(MappedText.Builder output, MappedText value)
    {
        var isPrimary = SyntaxFactory.ParseExpression(value.Text) is NameSyntax or MemberAccessExpressionSyntax
            or InvocationExpressionSyntax or ElementAccessExpressionSyntax or BaseObjectCreationExpressionSyntax;
        if (isPrimary) output.Add(value);
        else output.Add("(").Add(value).Add(")");
    }

    private void AddInitializer(MappedText.Builder output, List<MarkupAttribute> attributes, MarkupElement? childrenOf = null)
    {
        var separator = "{ ";
        foreach (var attribute in attributes)
        {
            AddName(output.Add(separator), attribute).Add(" = ").Add(LowerValue(attribute));
            separator = ", ";
        }
        if (childrenOf is not null) AddChildrenOf(output, childrenOf, separator, " = ");
        output.Add(" }");
    }

    private void AddChildrenOf(MappedText.Builder output, MarkupElement element, string separator, string assign)
    {
        if (element.Children.Count == 0) return;
        output.Add(separator + "children" + assign);
        if (element.Children is [MarkupHole hole] && Lower(hole.Code) is var code && IsLambda(code))
        {
            // A render prop (spec 2.3).
            output.Add(code);
            return;
        }

        output.Add("[");
        for (var i = 0; i < element.Children.Count; i++)
        {
            if (i > 0) output.Add(", ");
            LowerChild(output, element.Children[i]);
        }
        output.Add("]");
    }

    private void LowerChild(MappedText.Builder output, IMarkupChild child)
    {
        switch (child)
        {
            case MarkupText text: output.Add(Literal(text.Text)); break;
            case MarkupHole hole: output.Add("global::Csx.Html.Child(").Add(Lower(hole.Code)).Add(")"); break;
            case MarkupElement element: LowerElement(output, element); break;
        }
    }

    /// <summary>
    /// An object initializer. Spreads and names with "-" go through indexers on HtmlProps, which keeps the source order.
    /// </summary>
    private void AddIntrinsicProps(MappedText.Builder output, IReadOnlyList<MarkupAttribute> attributes)
    {
        output.Add("new() { ");
        var spreads = 0;
        foreach (var attribute in attributes)
        {
            if (attribute.IsSpread) output.Add($"[{spreads++}] = ").Add(LowerValue(attribute));
            else if (attribute.Name.Contains("-")) AddDashedAttribute(output, attribute);
            else AddIntrinsicProperty(output, attribute);
            output.Add(", ");
        }
        output.Add("}");
    }

    private void AddDashedAttribute(MappedText.Builder output, MarkupAttribute attribute)
    {
        if (!attribute.Name.StartsWith("data-", StringComparison.Ordinal) && !attribute.Name.StartsWith("aria-", StringComparison.Ordinal))
            Report(DiagnosticIds.BadAttribute, $"'{attribute.Name}' isn't an attribute. Only data-* and aria-* names can have a '-'.", attribute.NameSpan);
        output.Add($"[{Literal(attribute.Name)}] = ").Add(LowerValue(attribute));
    }

    private void AddIntrinsicProperty(MappedText.Builder output, MarkupAttribute attribute)
    {
        var value = LowerValue(attribute);
        AddName(output, attribute).Add(" = ");
        // Html.onClick.Of accepts every handler shape (spec 5.3). A literal null would be ambiguous there.
        var isHandler = attribute.Name is ['o', 'n', >= 'A' and <= 'Z', ..] && attribute.Value is MarkupHole && value.Text.Trim() != "null";
        if (isHandler) output.Add("global::Csx.Html.").AddFor(attribute.NameSpan, attribute.Name).Add(".Of(").Add(value).Add(")");
        else output.Add(value);
    }

    private MappedText LowerValue(MarkupAttribute attribute)
    {
        if (attribute.Value is MarkupHole hole) return Lower(hole.Code);
        var output = new MappedText.Builder(source);
        return (attribute.Value is MarkupText text
            ? output.AddFor(text.Span, Literal(text.Text))
            : output.AddFor(attribute.NameSpan, "true")).Build();
    }

    private static bool IsLambda(MappedText code) =>
        SyntaxFactory.ParseExpression(code.Text) is AnonymousFunctionExpressionSyntax;

    private static MappedText.Builder AddName(MappedText.Builder output, MarkupAttribute attribute) =>
        output.Add(EscapePrefix(attribute.Name)).AddSource(attribute.NameSpan);

    private static string EscapePrefix(string name) =>
        SyntaxFacts.GetKeywordKind(name) == SyntaxKind.None ? "" : "@";

    private static string Literal(string text) => SymbolDisplay.FormatLiteral(text, quote: true);

    private void Report(string id, string message, TextSpan span) => diagnostics.Add(new(id, message, span));
}
