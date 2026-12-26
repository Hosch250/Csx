using Mono.Cecil;

namespace Fibra.Build.Splitting;

internal static class CecilExtensions
{
    public static TypeDefinition Outermost(this TypeDefinition type) => type.DeclaringType is { } outer ? outer.Outermost() : type;

    /// <summary>Has the module initializer.</summary>
    public static bool IsModuleType(this TypeDefinition type) => type.FullName == "<Module>";

    public static IEnumerable<TypeDefinition> WithNested(this TypeDefinition type) => type.NestedTypes.SelectMany(WithNested).Prepend(type);
}
