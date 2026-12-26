using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Fibra.Compiler;

/// <summary>Spreads on components (spec 3.3).</summary>
internal sealed partial class MarkupLowering
{
    /// <summary>
    /// The Props for CreateFrom, so that what comes later wins (spec 3.3): "a={1} {...p} b={2} {...q} c={3}" becomes
    /// q.__Over(p.__Under(a: 1) with { b = 2 }) with { c = 3 }.
    /// </summary>
    private void AddSpreadArguments(MappedText.Builder output, MarkupElement element)
    {
        MappedText? props = null;
        var pending = new List<MarkupAttribute>();
        foreach (var attribute in element.Attributes.Where(a => a.Name != "key"))
        {
            if (!attribute.IsSpread)
            {
                if (!IsDashed(attribute)) pending.Add(attribute);
                continue;
            }
            props = props is null ? SpreadOver(attribute, element, pending) : SpreadOver(attribute, WithAttributes(props, element, pending));
            pending.Clear();
        }
        output.Add(WithAttributes(props!, element, pending, withChildren: true));
        if (element.Attributes.FirstOrDefault(a => a.Name == "key") is { } key) output.Add(", key: ").Add(LowerValue(key));
    }

    private MappedText SpreadOver(MarkupAttribute spread, MappedText props)
    {
        var output = new MappedText.Builder(source);
        AddWithOperand(output, LowerValue(spread));
        return output.Add(".__Over(").Add(props).Add(")").Build();
    }

    /// <summary>Attributes alone can't be a Props yet, because they may lack required ones.</summary>
    private MappedText SpreadOver(MarkupAttribute spread, MarkupElement element, List<MarkupAttribute> attributes)
    {
        var output = new MappedText.Builder(source);
        AddWithOperand(output, LowerValue(spread));
        var separator = ".__Under(";
        foreach (var attribute in attributes)
        {
            output.Add(separator).AddName(attribute.NameSpan).Add(": ").Add(LowerProp(element, attribute));
            separator = ", ";
        }
        return (attributes.Count > 0 ? output.Add(")") : output).Build();
    }

    private MappedText WithAttributes(MappedText props, MarkupElement element, List<MarkupAttribute> attributes, bool withChildren = false)
    {
        if (attributes.Count == 0 && !(withChildren && element.Children.Count > 0)) return props;
        var output = new MappedText.Builder(source).Add(props);
        AddInitializer(output.Add(" with "), attributes, a => LowerProp(element, a), withChildren ? element : null);
        return output.Build();
    }

    /// <summary>Parenthesizes only what needs it: C# would read "(p) with" as a cast.</summary>
    private static void AddWithOperand(MappedText.Builder output, MappedText value)
    {
        var isPrimary = SyntaxFactory.ParseExpression(value.Text) is NameSyntax or MemberAccessExpressionSyntax
            or InvocationExpressionSyntax or ElementAccessExpressionSyntax or BaseObjectCreationExpressionSyntax;
        if (isPrimary) output.Add(value);
        else output.Add("(").Add(value).Add(")");
    }
}
