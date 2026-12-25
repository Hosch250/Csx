using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace Fibra.Compiler;

/// <summary>Replaces markup with the C# calls of spec 6.4.</summary>
/// <param name="keepsErrors">
/// Whether to lower what was reported as an error too. Builds leave it out, because C# would report it again. The editor
/// needs it, to complete code in it.
/// </param>
internal sealed class MarkupLowering(string source, ComponentIndex components, List<CsxDiagnostic> diagnostics, bool keepsErrors)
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
        output.Add("global::Fibra.Html.").AddName(element.NameSpan).Add("(");
        if (element.Attributes.Count == 0) output.Add("null");
        else AddIntrinsicProps(output, element.Name, element.Attributes, components.Html?.PropsTypeOf(element.Name), ControlOf(element.Name));
        foreach (var child in element.Children)
        {
            output.Add(", ");
            LowerChild(output, child);
        }
        output.Add(")");
    }

    private void LowerComponent(MappedText.Builder output, MarkupElement element)
    {
        if (element.Name == "") output.Add("global::Fibra.Fragment");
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
        var signature = components.FindRest(element.Name);
        var rest = element.Attributes.Where(a => IsRest(a, signature)).ToList();
        var separator = "";
        foreach (var attribute in element.Attributes.Except(rest))
        {
            if (attribute.Name.Contains("-"))
            {
                Report(DiagnosticIds.BadAttribute, $"'{attribute.Name}' needs an HTML element, or a component with a [Rest] parameter for one.", attribute.NameSpan);
                continue;
            }
            output.Add(separator).AddName(attribute.NameSpan).Add(": ").Add(LowerValue(attribute));
            separator = ", ";
        }
        if (rest.Count > 0)
        {
            output.Add($"{separator}{signature!.RestName}: ");
            if (signature.Rest == RestKind.Intrinsic) AddIntrinsicProps(output, element.Name, rest, signature.RestType, ControlOf(signature.RestType));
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
            output.Add(separator).AddName(attribute.NameSpan).Add(" = ").Add(LowerValue(attribute));
            separator = ", ";
        }
        if (childrenOf is not null) AddChildrenOf(output, childrenOf, separator, " = ");
        output.Add(" }");
    }

    private void AddChildrenOf(MappedText.Builder output, MarkupElement element, string separator, string assign)
    {
        if (element.Children.Count == 0) return;
        // C# reports a component that takes no children at this name.
        output.Add(separator).AddFor(element.NameSpan, "children").Add(assign);
        if (element.Children is [MarkupHole hole] && Lower(hole.Code) is var code && IsLambda(code))
        {
            // A render prop (spec 2.3).
            output.Add(code);
            return;
        }
        var content = ContentOf(element);
        if (components.ChildrenFunctionOf(element.Name) is { } function)
        {
            Report(DiagnosticIds.NotAFunction, $"The content of <{element.Name}> must be one lambda, of type '{function}'. Pass anything else as 'children={{…}}'.", content);
            if (!keepsErrors)
            {
                output.Add("default!");
                return;
            }
        }

        // C# reports children of a type that isn't a list of nodes here.
        output.AddFor(content, "[");
        for (var i = 0; i < element.Children.Count; i++)
        {
            if (i > 0) output.Add(", ");
            LowerChild(output, element.Children[i]);
        }
        output.Add("]");
    }

    /// <summary>Where the children are, without the whitespace around them.</summary>
    private TextSpan ContentOf(MarkupElement element)
    {
        var (start, end) = (element.Children[0].Span.Start, element.Children[element.Children.Count - 1].Span.End);
        while (start < end && char.IsWhiteSpace(source[start])) start++;
        while (end > start && char.IsWhiteSpace(source[end - 1])) end--;
        return TextSpan.FromBounds(start, end);
    }

    private void LowerChild(MappedText.Builder output, IMarkupChild child)
    {
        switch (child)
        {
            case MarkupText text: output.Add(Literal(text.Text)); break;
            case MarkupHole hole: output.Add("global::Fibra.Html.Child(").Add(Lower(hole.Code)).Add(")"); break;
            case MarkupElement element: LowerElement(output, element); break;
        }
    }

    /// <summary>
    /// An object initializer. Spreads and names with "-" go through indexers on HtmlProps, which keeps the source order.
    /// </summary>
    /// <param name="propsType">The type to look the attributes up in. Null when it isn't known.</param>
    /// <param name="control">See <see cref="ControlOf"/>.</param>
    private void AddIntrinsicProps(MappedText.Builder output, string tag, IReadOnlyList<MarkupAttribute> attributes, string? propsType, string? control)
    {
        output.Add("new() { ");
        var spreads = 0;
        foreach (var attribute in attributes)
        {
            if (attribute.IsSpread) output.Add($"[{spreads++}] = ").Add(LowerValue(attribute));
            else if (attribute.Name.Contains("-")) AddDashedAttribute(output, attribute);
            else if (IsKnown(tag, attribute, propsType) || keepsErrors) AddIntrinsicProperty(output, attribute, control);
            else continue;
            output.Add(", ");
        }
        output.Add("}");
    }

    private bool IsKnown(string tag, MarkupAttribute attribute, string? propsType)
    {
        if (components.Html is not { } html || !html.Lacks(propsType, attribute.Name)) return true;
        var meant = html.Suggest(propsType, attribute.Name);
        var hint = meant is null ? "" : $" Did you mean '{meant}'?";
        diagnostics.Add(new(DiagnosticIds.UnknownAttribute, $"<{tag}> has no attribute '{attribute.Name}'.{hint}", attribute.NameSpan) { Replacement = meant });
        return false;
    }

    /// <summary>The form controls have their own Html.xOnChange, which types e.Target. Null for other elements.</summary>
    private static string? ControlOf(string tagOrPropsType) => tagOrPropsType switch
    {
        "input" or "InputProps" => "input",
        "select" or "SelectProps" => "select",
        "textarea" or "TextareaProps" => "textarea",
        _ => null,
    };

    private void AddDashedAttribute(MappedText.Builder output, MarkupAttribute attribute)
    {
        if (!attribute.Name.StartsWith("data-", StringComparison.Ordinal) && !attribute.Name.StartsWith("aria-", StringComparison.Ordinal))
            Report(DiagnosticIds.BadAttribute, $"'{attribute.Name}' isn't an attribute. Only data-* and aria-* names can have a '-'.", attribute.NameSpan);
        output.Add($"[{Literal(attribute.Name)}] = ").Add(LowerValue(attribute));
    }

    private void AddIntrinsicProperty(MappedText.Builder output, MarkupAttribute attribute, string? control)
    {
        CheckSafety(attribute);
        var value = LowerValue(attribute);
        output.AddName(attribute.NameSpan).Add(" = ");
        // Html.onClick.Of accepts every handler shape (spec 5.3), and Html.action.Of every form action. A literal null would be ambiguous there.
        var isHandler = attribute.Name is ['o', 'n', >= 'A' and <= 'Z', ..] or "action" or "formAction" && attribute.Value is MarkupHole && value.Text.Trim() != "null";
        var holder = attribute.Name == "onChange" && control is not null ? control + "OnChange" : attribute.Name;
        if (isHandler) output.Add("global::Fibra.Html.").AddFor(attribute.NameSpan, holder).Add(".Of(").Add(value).Add(")");
        else output.Add(value);
    }

    /// <summary>Spec 5.5.</summary>
    private void CheckSafety(MarkupAttribute attribute)
    {
        if (attribute.Name == "dangerouslySetInnerHTML")
            Report(DiagnosticIds.RawHtml, "This HTML isn't escaped. Make sure that none of it comes from a user.", attribute.NameSpan);
        var constant = attribute.Value switch
        {
            MarkupText text => text.Text,
            MarkupHole hole when SyntaxFactory.ParseExpression(Lower(hole.Code).Text) is LiteralExpressionSyntax literal => literal.Token.ValueText,
            _ => "",
        };
        // Browsers skip these characters.
        constant = constant.TrimStart().Replace("\t", "").Replace("\r", "").Replace("\n", "");
        if (attribute.Name is "href" or "src" or "action" or "formAction" or "xlinkHref" && constant.StartsWith("javascript:", StringComparison.OrdinalIgnoreCase))
            Report(DiagnosticIds.ScriptUrl, "javascript: URLs are blocked. Use an event handler instead.", attribute.Value!.Span);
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

    private static string Literal(string text) => SymbolDisplay.FormatLiteral(text, quote: true);

    private void Report(string id, string message, TextSpan span) => diagnostics.Add(new(id, message, span));
}
