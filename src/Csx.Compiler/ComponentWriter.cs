using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Csx.Compiler;

/// <summary>Writes the class a component lowers to (spec 6.3).</summary>
/// <param name="code">The file after the markup was lowered. The declaration's spans refer to it.</param>
internal sealed class ComponentWriter(MappedText code, ComponentDeclaration component, string fileName, MappedText.Builder output)
{
    private const string PropsBase = "global::Csx.PropsBase", Element = "global::Csx.Element", Node = "global::Csx.Node?";

    private string TypeArguments => component.TypeParameters is { } list
        ? $"<{string.Join(", ", list.Parameters.Select(p => p.Identifier.Text))}>" : "";
    private string Self => component.Identifier.Text + TypeArguments;

    public void Write(bool withBody)
    {
        output.Add("\n");
        foreach (var line in component.Node.GetLeadingTrivia().ToFullString().Split('\n').Select(l => l.Trim()))
            if (line.StartsWith("///", StringComparison.Ordinal)) output.Add(line + "\n");
        foreach (var attributes in component.Attributes) Copy(attributes).Add("\n");
        WriteClassStart("sealed ").Add($"{TypeArguments} : global::Csx.IComponent<{Self}.Props>");
        WriteConstraints();
        output.Add("\n{\n");
        WriteProps();
        // C# infers type arguments for methods but not for types, so a generic component's Create goes on a
        // non-generic class of the same name.
        if (component.TypeParameters is null) WriteCreateMethods();
        WriteRender(withBody);
        output.Add("}\n");

        if (component.TypeParameters is null) return;
        WriteClassStart("static ").Add("\n{\n");
        WriteCreateMethods();
        output.Add("}\n");
    }

    private MappedText.Builder WriteClassStart(string kind)
    {
        output.Add($"[global::Csx.Component({SymbolDisplay.FormatLiteral(fileName, quote: true)})]\n");
        if (component.Modifiers.Count == 0) output.Add("internal");
        foreach (var modifier in component.Modifiers) Copy(modifier).Add(" ");
        output.Add($" {kind}partial class ");
        return Copy(component.Identifier);
    }

    private void WriteProps()
    {
        output.Add($"public sealed record Props : {PropsBase}\n{{\n");
        for (var i = 0; i < component.Props.Count; i++) WriteProp(component.Props[i], i);
        output.Add("}\n");
    }

    private void WriteProp(Prop prop, int index)
    {
        if (prop.Default is not { } defaultValue)
        {
            Copy(prop.Type, prop.IsRequired ? "public required " : "public ").Add($" {prop.Name} {{ get; init; }}\n");
            return;
        }

        // Remembers whether the caller set it, so the default stays in this assembly. The const makes C# check that the
        // default is a constant; nullable value types can't be const.
        var isConst = prop.Type is not NullableTypeSyntax || prop.Type.ToString() == "string?";
        Copy(prop.Type, isConst ? "private const " : "private static readonly ").Add($" _default{index} = ");
        Copy(defaultValue).Add($";\nprivate readonly bool _isSet{index};\n");
        Copy(prop.Type, "private readonly ").Add($" _value{index};\n");
        Copy(prop.Type, "public ").Add(
            $" {prop.Name} {{ get => _isSet{index} ? _value{index} : _default{index}; init {{ _value{index} = value; _isSet{index} = true; }} }}\n");
    }

    private void WriteCreateMethods()
    {
        var required = component.Props.Where(p => p.IsRequired).ToList();
        var optional = component.Props.Where(p => !p.IsRequired).ToList();

        output.Add($"public static {Element} Create{TypeArguments}(");
        foreach (var prop in required) WriteParameter(prop, "").Add(", ");
        foreach (var prop in optional) WriteParameter(prop, " = default").Add(", ");
        output.Add("object? key = null)");
        WriteConstraints(forMethod: true);
        output.Add($"\n{{\nvar __props = new {Self}.Props {{ ");
        foreach (var prop in component.Props.Where(p => p.Default is null)) output.Add($"{prop.Name} = {prop.Name}, ");
        output.Add("};\n");
        foreach (var prop in component.Props.Where(p => p.Default is not null))
            output.Add($"if ({prop.Name}.HasValue) __props = __props with {{ {prop.Name} = {prop.Name}.Value }};\n");
        output.Add("return CreateFrom(__props, key);\n}\n");

        output.Add($"public static {Element} CreateFrom{TypeArguments}({Self}.Props props, object? key = null)");
        WriteConstraints(forMethod: true);
        output.Add($" =>\nnew global::Csx.ComponentElement<{Self}, {Self}.Props>(props, key);\n");
    }

    private MappedText.Builder WriteParameter(Prop prop, string end)
    {
        if (prop.IsRest) output.Add("[global::Csx.Rest] ");
        return prop.Default is null
            ? Copy(prop.Type).Add($" {prop.Name}{end}")
            : Copy(prop.Type, "global::Csx.Optional<").Add($"> {prop.Name}{end}");
    }

    private void WriteRender(bool withBody)
    {
        output.Add($"public static {Node} Render(Props props) => Body({string.Join(", ", component.Props.Select(p => "props." + p.Name))});\n");
        output.Add($"private static {Node} Body(");
        for (var i = 0; i < component.Props.Count; i++)
            Copy(component.Props[i].Type, i == 0 ? "" : ", ").Add(" " + component.Props[i].Name);
        output.Add(")\n");

        SyntaxNode? body = withBody ? (SyntaxNode?)component.Body ?? component.ExpressionBody : null;
        if (body is null)
        {
            output.Add("=> throw new global::System.NotImplementedException();\n");
            return;
        }
        Copy(body).Add(MissingClosers(body));
        output.Add(body is BlockSyntax ? "\n" : ";\n");
    }

    /// <summary>The brackets a half-typed body lacks. Without them it would swallow the code after it.</summary>
    private static string MissingClosers(SyntaxNode body) => string.Concat(body.DescendantTokens()
        .Where(t => t.IsMissing && t.Kind() is SyntaxKind.CloseBraceToken or SyntaxKind.CloseParenToken or SyntaxKind.CloseBracketToken)
        .Select(t => SyntaxFacts.GetText(t.Kind())));

    private void WriteConstraints(bool forMethod = false)
    {
        if (forMethod && component.TypeParameters is null) return;
        foreach (var constraint in component.Constraints) Copy(constraint, " ");
    }

    private MappedText.Builder Copy(SyntaxNodeOrToken syntax, string before = "") => output.Add(before).Add(code, syntax.Span);
}
