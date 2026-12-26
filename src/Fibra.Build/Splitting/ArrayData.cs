using Mono.Cecil;

namespace Fibra.Build.Splitting;

/// <summary>The class where the compiler keeps the content of array literals. Each part gets one with what it uses.</summary>
internal static class ArrayData
{
    private const string Name = "<PrivateImplementationDetails>";

    public static bool IsFor(TypeDefinition type) => type.Outermost().Name == Name;

    public static void RemoveUnused(ModuleDefinition part)
    {
        if (part.Types.FirstOrDefault(type => type.Name == Name) is not { } data) return;
        var used = new HashSet<object>(part.Types.Where(type => type != data).SelectMany(type => type.WithNested())
            .SelectMany(type => type.Methods).Where(method => method.HasBody)
            .SelectMany(method => method.Body.Instructions).Select(i => i.Operand).OfType<FieldDefinition>());
        foreach (var field in data.Fields.Where(field => !used.Contains(field)).ToList()) data.Fields.Remove(field);
        // Each size of data has a type.
        var sizes = new HashSet<TypeReference>(data.Fields.Select(field => field.FieldType));
        foreach (var size in data.NestedTypes.Where(type => !sizes.Contains(type)).ToList()) data.NestedTypes.Remove(size);
    }
}
