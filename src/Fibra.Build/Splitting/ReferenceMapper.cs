using Mono.Cecil;

namespace Fibra.Build.Splitting;

/// <summary>Turns what a part refers to into references to the other parts, where it isn't its own.</summary>
internal sealed class ReferenceMapper(ModuleDefinition module, SplitPlan plan, string part)
{
    private readonly Dictionary<string, AssemblyNameReference> _assemblies = [];
    private readonly Dictionary<MemberReference, MemberReference> _mapped = [];
    private readonly HashSet<IMethodSignature> _signatures = [];

    public bool IsOwn(TypeDefinition type) => plan.PartOf(type) is not { } other || other == part;

    /// <summary>Changes the signature itself. Safe to call more than once.</summary>
    public void MapSignature(IMethodSignature signature)
    {
        if (!_signatures.Add(signature)) return;
        signature.ReturnType = Map(signature.ReturnType);
        foreach (var parameter in signature.Parameters) parameter.ParameterType = Map(parameter.ParameterType);
    }

    public TypeReference Map(TypeReference type)
    {
        switch (type)
        {
            case null or GenericParameter: return type!;
            case TypeDefinition definition: return IsOwn(definition) ? definition : (TypeReference)Once(definition, () => MapDefinition(definition));
            case GenericInstanceType generic: return MapArguments(generic, new GenericInstanceType(Map(generic.ElementType)));
            case ArrayType array: return MapArray(array);
            case ByReferenceType reference: return new ByReferenceType(Map(reference.ElementType));
            case PointerType pointer: return new PointerType(Map(pointer.ElementType));
            case PinnedType pinned: return new PinnedType(Map(pinned.ElementType));
            case RequiredModifierType required: return new RequiredModifierType(Map(required.ModifierType), Map(required.ElementType));
            case OptionalModifierType optional: return new OptionalModifierType(Map(optional.ModifierType), Map(optional.ElementType));
            case FunctionPointerType function: MapSignature(function); return function;
            default: return type;
        }
    }

    public MethodReference Map(MethodReference method) => method switch
    {
        GenericInstanceMethod generic => MapArguments(generic, new GenericInstanceMethod(Map(generic.ElementMethod))),
        MethodDefinition definition when IsOwn(definition.DeclaringType) => definition,
        _ => (MethodReference)Once(method, () => new MethodReference(method.Name, module.TypeSystem.Void, Map(method.DeclaringType))
        {
            HasThis = method.HasThis, ExplicitThis = method.ExplicitThis, CallingConvention = method.CallingConvention,
        }, copy => FinishMethod(method, (MethodReference)copy)),
    };

    public FieldReference Map(FieldReference field) => field is FieldDefinition definition && IsOwn(definition.DeclaringType)
        ? definition
        : (FieldReference)Once(field, () => new FieldReference(field.Name, Map(field.FieldType), Map(field.DeclaringType)));

    /// <param name="finish">For what can refer to the copy itself, such as a type parameter in a signature.</param>
    private MemberReference Once(MemberReference member, Func<MemberReference> copy, Action<MemberReference>? finish = null)
    {
        if (_mapped.TryGetValue(member, out var known)) return known;
        var made = _mapped[member] = copy();
        finish?.Invoke(made);
        return made;
    }

    private TypeReference MapDefinition(TypeDefinition type)
    {
        var scope = type.DeclaringType is null ? AssemblyOf(plan.PartOf(type)!) : null;
        var reference = new TypeReference(type.Namespace, type.Name, module, scope, type.IsValueType);
        if (type.DeclaringType is not null) reference.DeclaringType = Map(type.DeclaringType);
        foreach (var parameter in type.GenericParameters) reference.GenericParameters.Add(new(parameter.Name, reference));
        return reference;
    }

    private void FinishMethod(MethodReference method, MethodReference copy)
    {
        foreach (var parameter in method.GenericParameters) copy.GenericParameters.Add(new(parameter.Name, copy));
        copy.ReturnType = Map(method.ReturnType);
        foreach (var parameter in method.Parameters) copy.Parameters.Add(new(Map(parameter.ParameterType)));
    }

    private T MapArguments<T>(IGenericInstance from, T to) where T : IGenericInstance
    {
        foreach (var argument in from.GenericArguments) to.GenericArguments.Add(Map(argument));
        return to;
    }

    private ArrayType MapArray(ArrayType array)
    {
        var mapped = new ArrayType(Map(array.ElementType));
        if (array.IsVector) return mapped;
        mapped.Dimensions.Clear();
        foreach (var dimension in array.Dimensions) mapped.Dimensions.Add(dimension);
        return mapped;
    }

    private AssemblyNameReference AssemblyOf(string name)
    {
        if (_assemblies.TryGetValue(name, out var known)) return known;
        var reference = _assemblies[name] = new(name, module.Assembly.Name.Version);
        module.AssemblyReferences.Add(reference);
        return reference;
    }
}
