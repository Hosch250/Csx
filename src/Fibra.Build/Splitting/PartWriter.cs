using Mono.Cecil;

namespace Fibra.Build.Splitting;

/// <summary>
/// Makes one part of the app: a copy of the whole assembly, without the types of the other parts. What's left becomes
/// public, because another assembly can't use anything else.
/// </summary>
internal sealed class PartWriter
{
    private readonly ModuleDefinition _module;
    private readonly ReferenceMapper _references;

    private PartWriter(ModuleDefinition module, SplitPlan plan, string part)
    {
        _module = module;
        _references = new(module, plan, part);
    }

    /// <param name="app">This part's own copy, which changes.</param>
    public static void Write(ModuleDefinition app, SplitPlan plan, string part, string path)
    {
        var writer = new PartWriter(app, plan, part);
        writer.RemoveOthers();
        if (part != plan.App) writer.BecomeLibrary(part);
        writer.Save(path);
    }

    private void RemoveOthers()
    {
        var types = _module.Types.ToLookup(_references.IsOwn);
        foreach (var type in types[true]) MapType(type);
        MapAttributes(_module.Assembly);
        MapAttributes(_module);
        foreach (var type in types[false]) _module.Types.Remove(type);
    }

    private void BecomeLibrary(string name)
    {
        _module.EntryPoint = null;
        _module.Kind = ModuleKind.Dll;
        _module.Resources.Clear();
        _module.Name = name + ".dll";
        _module.Assembly.Name.Name = name;
        _module.Mvid = Guid.NewGuid();
        // The module initializer runs once, in the app.
        _module.Types.First(type => type.IsModuleType()).Methods.Clear();
    }

    /// <summary>Writes it twice, because the list of references only shows what's used after the first time.</summary>
    private void Save(string path)
    {
        ArrayData.RemoveUnused(_module);
        using var first = new MemoryStream();
        _module.Write(first);
        first.Position = 0;
        using var written = ModuleDefinition.ReadModule(first);
        var used = new HashSet<string>(written.GetTypeReferences().Select(type => type.Scope.Name));
        foreach (var unused in written.AssemblyReferences.Where(a => !used.Contains(a.Name)).ToList()) written.AssemblyReferences.Remove(unused);
        written.Write(path);
    }

    private void MapType(TypeDefinition type)
    {
        if (type.IsNested) type.IsNestedPublic = true;
        else if (!type.IsModuleType()) type.IsPublic = true;
        MapAttributes(type);
        MapConstraints(type);
        type.BaseType = _references.Map(type.BaseType);
        foreach (var implemented in type.Interfaces) { implemented.InterfaceType = _references.Map(implemented.InterfaceType); MapAttributes(implemented); }
        foreach (var field in type.Fields) { field.FieldType = _references.Map(field.FieldType); field.IsPublic = true; MapAttributes(field); }
        foreach (var property in type.Properties) { property.PropertyType = _references.Map(property.PropertyType); MapAttributes(property); }
        foreach (var added in type.Events) { added.EventType = _references.Map(added.EventType); MapAttributes(added); }
        foreach (var method in type.Methods) MapMethod(method);
        foreach (var nested in type.NestedTypes) MapType(nested);
    }

    private void MapMethod(MethodDefinition method)
    {
        // An override can't be less visible than what it overrides, so all of them stay protected.
        var staysProtected = method is { IsVirtual: true, IsFamily: true };
        if (!staysProtected && method is not { IsConstructor: true, IsStatic: true }) method.IsPublic = true;
        MapConstraints(method);
        _references.MapSignature(method);
        MapAttributes(method);
        MapAttributes(method.MethodReturnType);
        foreach (var parameter in method.Parameters) MapAttributes(parameter);
        for (var i = 0; i < method.Overrides.Count; i++) method.Overrides[i] = _references.Map(method.Overrides[i]);
        if (method.HasBody) MapBody(method.Body);
    }

    private void MapBody(Mono.Cecil.Cil.MethodBody body)
    {
        foreach (var variable in body.Variables) variable.VariableType = _references.Map(variable.VariableType);
        foreach (var handler in body.ExceptionHandlers) handler.CatchType = _references.Map(handler.CatchType);
        foreach (var instruction in body.Instructions)
            switch (instruction.Operand)
            {
                case TypeReference type: instruction.Operand = _references.Map(type); break;
                case MethodReference method: instruction.Operand = _references.Map(method); break;
                case FieldReference field: instruction.Operand = _references.Map(field); break;
                case CallSite site: _references.MapSignature(site); break;
            }
    }

    private void MapConstraints(IGenericParameterProvider provider)
    {
        foreach (var parameter in provider.GenericParameters)
        {
            MapAttributes(parameter);
            foreach (var constraint in parameter.Constraints) { constraint.ConstraintType = _references.Map(constraint.ConstraintType); MapAttributes(constraint); }
        }
    }

    private void MapAttributes(ICustomAttributeProvider provider)
    {
        foreach (var attribute in provider.CustomAttributes)
        {
            for (var i = 0; i < attribute.ConstructorArguments.Count; i++) attribute.ConstructorArguments[i] = Map(attribute.ConstructorArguments[i]);
            MapNamed(attribute.Properties);
            MapNamed(attribute.Fields);
            attribute.Constructor = _references.Map(attribute.Constructor);
        }
    }

    private void MapNamed(IList<CustomAttributeNamedArgument> arguments)
    {
        for (var i = 0; i < arguments.Count; i++) arguments[i] = new(arguments[i].Name, Map(arguments[i].Argument));
    }

    private CustomAttributeArgument Map(CustomAttributeArgument argument) => new(_references.Map(argument.Type), argument.Value switch
    {
        TypeReference type => _references.Map(type),
        CustomAttributeArgument boxed => Map(boxed),
        CustomAttributeArgument[] list => list.Select(Map).ToArray(),
        var value => value,
    });
}
