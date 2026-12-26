namespace Fibra.Compiler;

/// <summary>
/// Writes a [Lazy] component of an app that publishing splits (spec 5.11). Its class only has what the rest of the app
/// needs. The body goes into a class of its own, and publishing moves that out of the app.
/// </summary>
internal sealed partial class ComponentWriter
{
    private bool IsSplit => splitsLazy && component.IsLazy;

    /// <summary>The body's class.</summary>
    private string CodeClass => $"__{component.Name}Code{TypeArguments}";

    private string FullName => space == "" ? component.Name : $"{space}.{component.Name}";
    private string CodeAssembly => $"global::Fibra.LazyAssembly.Get(\"{SplitAssembly.NameFor(FullName)}\")";

    private void WriteSplitCreateFrom()
    {
        output.Add($" =>\nnew global::Fibra.LazyElement(\"{FullName}\", {CodeAssembly}, () => new global::Fibra.ComponentElement<{CodeClass}, {Self}.Props>(props, null), key);\n");
        output.Add("/// <summary>Starts to download the component's code, so that it's there when the component renders.</summary>\n");
        output.Add($"public static global::System.Threading.Tasks.Task Preload() => {CodeAssembly}.LoadAsync();\n");
    }

    private void WriteCodeClass(bool withBody)
    {
        output.Add(HiddenInEditors + $"[global::Fibra.LazyCode(\"{SplitAssembly.NameFor(FullName)}\")]\n");
        // The renderer looks for it on the class that renders.
        if (ComponentDeclaration.HasAttribute(component.Attributes, "Memo")) output.Add("[global::Fibra.Memo]\n");
        output.Add($"internal sealed class {CodeClass} : global::Fibra.IComponent<{Self}.Props>");
        WriteConstraints();
        output.Add("\n{\n");
        WriteRender(withBody);
        output.Add("}\n");
    }
}
