using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Fibra.Compiler;

/// <summary>The rules for top-level functions (spec 2.2 and 2.3).</summary>
internal static class DeclarationChecks
{
    /// <summary>Returns whether the function can be lowered to a component.</summary>
    public static bool Check(ComponentDeclaration component, bool splitsLazy, Action<string, string, SyntaxNodeOrToken> report)
    {
        var name = component.Name;
        if (component.ReturnType.ToString() is not ("Node" or "Fibra.Node" or "global::Fibra.Node"))
        {
            report(DiagnosticIds.NotANode, $"'{name}' must return Node. Put helpers and hooks in a class.", component.ReturnType);
            return false;
        }
        if (name.Length > 0 && !char.IsUpper(name[0]))
            report(DiagnosticIds.LowercaseComponent, $"The component name '{name}' must start with an uppercase letter, because a lowercase tag means an HTML element.", component.Identifier);

        foreach (var prop in component.Props) Check(prop, report);
        foreach (var rest in component.Props.Where(p => p.IsRest).Skip(1))
            report(DiagnosticIds.SecondRest, "A component can have only one [Rest] parameter.", rest.Parameter);
        if (component.IsLazy && !splitsLazy && !component.Modifiers.Any(SyntaxKind.PublicKeyword))
            report(DiagnosticIds.LazyNotPublic, $"The [Lazy] component '{name}' must be public, because it is loaded from another project.", component.Identifier);
        return name.Length > 0 && component.Props.All(p => p.PlainName != "key");
    }

    private static void Check(Prop prop, Action<string, string, SyntaxNodeOrToken> report)
    {
        if (prop.PlainName == "key")
            report(DiagnosticIds.ReservedProp, "'key' is reserved for reconciliation and can't be a prop.", prop.Parameter.Identifier);
        if (prop.PlainName == "ref" && prop is not { TypeName: "Ref", Type: NullableTypeSyntax })
            report(DiagnosticIds.BadRefParameter, "A parameter named '@ref' must have the type 'Ref<T>?'.", prop.Type);
        if (prop.IsRest && !prop.TypeName.EndsWith("Props", StringComparison.Ordinal))
            report(DiagnosticIds.BadRestType, "A [Rest] parameter must have a props type, such as 'Html.ButtonProps?' or 'Card.Props?'.", prop.Type);
    }
}
