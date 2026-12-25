using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Fibra.Compiler;

internal sealed partial class ComponentWriter
{
    /// <summary>What spreads lower to: __Under fills in the props that aren't set, from attributes, and __Over from another Props.</summary>
    private void WriteMergeMethods()
    {
        const string hidden = "[global::System.ComponentModel.EditorBrowsable(global::System.ComponentModel.EditorBrowsableState.Never)]\n";
        output.Add(hidden + "public Props __Under(");
        for (var i = 0; i < component.Props.Count; i++) WriteParameter(component.Props[i], " = default!", isAttributed: false).Add(i < component.Props.Count - 1 ? ", " : "");
        output.Add(")\n{\nvar __props = this;\n");
        for (var i = 0; i < component.Props.Count; i++) WriteFill(component.Props[i], i);
        output.Add("return __props;\n}\n");

        var arguments = component.Props.Select((prop, i) => prop.Default is null
            ? $"{prop.Name}: __other.{prop.Name}"
            : $"{prop.Name}: __other._isSet{i} ? new(__other._value{i}) : default");
        output.Add($"{hidden}public Props __Over(Props __other) => __Under({string.Join(", ", arguments)});\n");
    }

    private void WriteFill(Prop prop, int index)
    {
        var name = prop.Name;
        if (prop.IsRequired) return; // The spread always has it.
        if (prop.Default is not null) output.Add($"if (!_isSet{index} && {name}.HasValue) __props = __props with {{ {name} = {name}.Value }};\n");
        else if (prop is { IsRest: true, IsIntrinsicProps: true }) output.Add($"if ({name} is not null) __props = __props with {{ {name} = new() {{ [0] = {name}, [1] = this.{name} }} }};\n");
        else
        {
            // Without a "?", as in "Children children = default", its default value counts as not set.
            if (prop.Type is NullableTypeSyntax) output.Add($"if (this.{name} is null)");
            else Copy(prop.Type, "if (global::System.Collections.Generic.EqualityComparer<").Add($">.Default.Equals(this.{name}, default!))");
            output.Add($" __props = __props with {{ {name} = {name} }};\n");
        }
    }
}
