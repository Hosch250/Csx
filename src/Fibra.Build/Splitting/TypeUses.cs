using Mono.Cecil;
using Mono.Cecil.Cil;

namespace Fibra.Build.Splitting;

/// <summary>Finds the app's types that one of its types can't do without. Nested types count as the one around them.</summary>
internal sealed class TypeUses
{
    private readonly HashSet<string> _found = [];

    private TypeUses() { }

    public static HashSet<string> Of(TypeDefinition type)
    {
        var uses = new TypeUses();
        uses.AddAll(type);
        uses._found.Remove(type.FullName);
        return uses._found;
    }

    private void AddAll(TypeDefinition type)
    {
        AddAttributes(type);
        Add(type.BaseType);
        foreach (var implemented in type.Interfaces) Add(implemented.InterfaceType);
        AddConstraints(type);
        foreach (var field in type.Fields) { Add(field.FieldType); AddAttributes(field); }
        foreach (var property in type.Properties) AddAttributes(property);
        foreach (var method in type.Methods) AddMethod(method);
        foreach (var nested in type.NestedTypes) AddAll(nested);
    }

    private void AddMethod(MethodDefinition method)
    {
        Add(method);
        AddAttributes(method);
        AddConstraints(method);
        foreach (var parameter in method.Parameters) AddAttributes(parameter);
        foreach (var overridden in method.Overrides) Add(overridden);
        if (method.HasBody) AddBody(method.Body);
    }

    private void AddBody(MethodBody body)
    {
        foreach (var variable in body.Variables) Add(variable.VariableType);
        foreach (var handler in body.ExceptionHandlers) Add(handler.CatchType);
        foreach (var instruction in body.Instructions)
            switch (instruction.Operand)
            {
                case TypeReference type: Add(type); break;
                case MethodReference method: Add(method); break;
                case FieldReference field: Add(field.DeclaringType); Add(field.FieldType); break;
                case CallSite site: AddSignature(site); break;
            }
    }

    private void AddSignature(IMethodSignature signature)
    {
        Add(signature.ReturnType);
        foreach (var parameter in signature.Parameters) Add(parameter.ParameterType);
    }

    private void Add(MethodReference method)
    {
        Add(method.DeclaringType);
        AddSignature(method);
        if (method is not GenericInstanceMethod generic) return;
        foreach (var argument in generic.GenericArguments) Add(argument);
        Add(generic.ElementMethod);
    }

    private void AddConstraints(IGenericParameterProvider provider)
    {
        foreach (var constraint in provider.GenericParameters.SelectMany(p => p.Constraints)) Add(constraint.ConstraintType);
    }

    private void AddAttributes(ICustomAttributeProvider provider)
    {
        foreach (var attribute in provider.CustomAttributes)
        {
            Add(attribute.Constructor);
            foreach (var argument in attribute.ConstructorArguments.Concat(attribute.Properties.Select(p => p.Argument)).Concat(attribute.Fields.Select(f => f.Argument)))
                AddArgument(argument);
        }
    }

    private void AddArgument(CustomAttributeArgument argument)
    {
        Add(argument.Type);
        if (argument.Value is TypeReference type) Add(type);
        else if (argument.Value is CustomAttributeArgument boxed) AddArgument(boxed);
        else if (argument.Value is CustomAttributeArgument[] list) foreach (var item in list) AddArgument(item);
    }

    private void Add(TypeReference? type)
    {
        switch (type)
        {
            case GenericInstanceType generic:
                Add(generic.ElementType);
                foreach (var argument in generic.GenericArguments) Add(argument);
                break;
            case FunctionPointerType pointer: AddSignature(pointer); break;
            case IModifierType modified: Add(modified.ModifierType); Add(modified.ElementType); break;
            case TypeSpecification specification: Add(specification.ElementType); break;
            case TypeDefinition definition when !ArrayData.IsFor(definition): _found.Add(definition.Outermost().FullName); break;
        }
    }
}
