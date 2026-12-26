using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Fibra.Compiler;

/// <summary>Writes the class a component lowers to (spec 6.3).</summary>
/// <param name="space">The namespace, or "".</param>
/// <param name="splitsLazy">Whether publishing moves the code of [Lazy] components out of this project.</param>
/// <param name="code">The file after the markup was lowered. The declaration's spans refer to it.</param>
internal sealed partial class ComponentWriter(
    MappedText code, ComponentDeclaration component, string fileName, string space, bool splitsLazy, MappedText.Builder output)
{
    private const string PropsBase = "global::Fibra.PropsBase", Element = "global::Fibra.Element", Node = "global::Fibra.Node?";
    private const string HiddenInEditors = "[global::System.ComponentModel.EditorBrowsable(global::System.ComponentModel.EditorBrowsableState.Never)]\n";

    private string TypeArguments => component.TypeParameters is { } list
        ? $"<{string.Join(", ", list.Parameters.Select(p => p.Identifier.Text))}>" : "";
    private string Self => component.Identifier.Text + TypeArguments;

    /// <summary>The classes that have a Create method, and how each differs.</summary>
    private enum CreateKind
    {
        /// <summary>What a tag with the component's name lowers to.</summary>
        Component,
        /// <summary>An extension on Component&lt;Props&gt;, for tags whose name is a variable (spec 2.4).</summary>
        Value,
        /// <summary>What another project reaches a [Lazy] component through (spec 5.11).</summary>
        LazyEntry,
    }

    public void Write(bool withBody)
    {
        output.Add("\n");
        foreach (var line in component.Node.GetLeadingTrivia().ToFullString().Split('\n').Select(l => l.Trim()))
            if (line.StartsWith("///", StringComparison.Ordinal)) output.Add(line + "\n");
        foreach (var attributes in component.Attributes) Copy(attributes).Add("\n");
        WriteClassStart("sealed ").Add(TypeArguments);
        if (!IsSplit) output.Add($" : global::Fibra.IComponent<{Self}.Props>");
        WriteConstraints();
        output.Add("\n{\n");
        WriteProps();
        output.Add($"public static global::Fibra.Component<Props> Component {{ get; }} = new(typeof({Self}), {Factory});\n");
        // C# infers type arguments for methods but not for types, so a generic component's Create goes on a
        // non-generic class of the same name.
        if (component.TypeParameters is null) WriteCreateMethods();
        if (!IsSplit) WriteRender(withBody);
        output.Add("}\n");

        if (component.TypeParameters is not null)
        {
            WriteClassStart("static ").Add("\n{\n");
            WriteCreateMethods();
            output.Add("}\n");
        }
        WriteHelperClass(CreateKind.Value);
        if (IsSplit) WriteCodeClass(withBody);
        else if (component.IsLazy) WriteHelperClass(CreateKind.LazyEntry);
    }

    private string Factory => IsSplit ? $"{component.Identifier.Text}.CreateFrom{TypeArguments}" : $"global::Fibra.ComponentFactory<{Self}, Props>.Create";

    private MappedText.Builder WriteClassStart(string kind)
    {
        output.Add($"[global::Fibra.Component({SymbolDisplay.FormatLiteral(fileName, quote: true)})]\n");
        WriteAccessibility();
        output.Add($" {kind}partial class ");
        return Copy(component.Identifier);
    }

    /// <summary>A [Lazy] component of a library is internal, so that an app can only reach it through its entry.</summary>
    private void WriteAccessibility()
    {
        if (component.Modifiers.Count == 0 || (component.IsLazy && !IsSplit)) output.Add("internal");
        else foreach (var modifier in component.Modifiers) Copy(modifier).Add(" ");
    }

    private void WriteHelperClass(CreateKind kind)
    {
        output.Add(HiddenInEditors);
        if (kind == CreateKind.LazyEntry) output.Add($"[global::Fibra.LazyEntry(\"{component.Name}\")]\npublic static class __{component.Name}Entry\n{{\n");
        else
        {
            WriteAccessibility();
            output.Add($" static class __{component.Name}Value\n{{\n");
        }
        WriteCreate(kind);
        output.Add("}\n");
    }

    private void WriteProps()
    {
        output.Add($"public sealed record Props : {PropsBase}\n{{\n");
        for (var i = 0; i < component.Props.Count; i++) WriteProp(component.Props[i], i);
        WriteMergeMethods();
        output.Add("}\n");
    }

    private void WriteProp(Prop prop, int index)
    {
        if (prop.Default is not { } defaultValue)
        {
            CopyName(Copy(prop.Type, prop.IsRequired ? "public required " : "public "), prop).Add(" { get; init; }\n");
            return;
        }

        // Remembers whether the caller set it, so the default stays in this assembly. The const makes C# check that the
        // default is a constant; nullable value types can't be const.
        var isConst = prop.Type is not NullableTypeSyntax || prop.Type.ToString() == "string?";
        Copy(prop.Type, isConst ? "private const " : "private static readonly ").Add($" _default{index} = ");
        Copy(defaultValue).Add($";\nprivate readonly bool _isSet{index};\n");
        Copy(prop.Type, "private readonly ").Add($" _value{index} = default!;\n");
        CopyName(Copy(prop.Type, "public "), prop).Add(
            $" {{ get => _isSet{index} ? _value{index} : _default{index}; init {{ _value{index} = value; _isSet{index} = true; }} }}\n");
    }

    private void WriteCreateMethods()
    {
        WriteCreate(CreateKind.Component);
        output.Add($"public static {Element} CreateFrom{TypeArguments}({Self}.Props props, object? key = null)");
        WriteConstraints(forMethod: true);
        if (IsSplit) WriteSplitCreateFrom();
        else output.Add($" =>\nnew global::Fibra.ComponentElement<{Self}, {Self}.Props>(props, key);\n");
    }

    /// <summary>Its parameters are the props, required ones first, as C# wants.</summary>
    private void WriteCreate(CreateKind kind)
    {
        output.Add($"public static {Element} Create{TypeArguments}(");
        if (kind == CreateKind.Value) output.Add($"this global::Fibra.Component<{Self}.Props> __component, ");
        foreach (var prop in component.Props.Where(p => p.IsRequired)) WriteParameter(prop, "").Add(", ");
        foreach (var prop in component.Props.Where(p => !p.IsRequired)) WriteParameter(prop, " = default").Add(", ");
        output.Add("object? key = null)");
        WriteConstraints(forMethod: true);

        output.Add($"\n{{\nvar __props = new {Self}.Props {{ ");
        foreach (var prop in component.Props.Where(p => p.Default is null)) output.Add($"{prop.Name} = {prop.Name}, ");
        output.Add("};\n");
        foreach (var prop in component.Props.Where(p => p.Default is not null))
            output.Add($"if ({prop.Name}.HasValue) __props = __props with {{ {prop.Name} = {prop.Name}.Value }};\n");
        var target = kind switch
        {
            CreateKind.Value => "__component.",
            CreateKind.LazyEntry => component.Identifier.Text + ".",
            _ => "",
        };
        output.Add($"return {target}CreateFrom(__props, key);\n}}\n");
    }

    private MappedText.Builder WriteParameter(Prop prop, string end, bool isAttributed = true)
    {
        if (prop.IsRest && isAttributed) output.Add("[global::Fibra.Rest] ");
        return prop.Default is null
            ? CopyName(Copy(prop.Type), prop).Add(end)
            : CopyName(Copy(prop.Type, "global::Fibra.Optional<").Add(">"), prop).Add(end);
    }

    private void WriteRender(bool withBody)
    {
        output.Add($"public static {Node} Render({(IsSplit ? Self + "." : "")}Props props) => Body({string.Join(", ", component.Props.Select(p => "props." + p.Name))});\n");
        output.Add($"private static {Node} Body(");
        for (var i = 0; i < component.Props.Count; i++)
            CopyName(Copy(component.Props[i].Type, i == 0 ? "" : ", "), component.Props[i]);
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

    private MappedText.Builder CopyName(MappedText.Builder after, Prop prop) =>
        after.Add(" ").Add(code, prop.Parameter.Identifier.Span, isName: true);
}
