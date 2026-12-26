using Fibra.Build.Splitting;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;
using Mono.Cecil;

namespace Fibra.Build;

/// <summary>
/// Takes the code of [Lazy] components out of a trimmed app (spec 5.11). FindLazyAssemblies then finds the parts and what
/// only they need, as it does for libraries.
/// </summary>
public sealed class SplitApp : Microsoft.Build.Utilities.Task
{
    [Required] public string App { get; set; } = "";
    [Required] public string OutputFolder { get; set; } = "";

    /// <summary>The app without that code. Empty when there's nothing to split.</summary>
    [Output] public ITaskItem[] Startup { get; set; } = [];

    /// <summary>The new assemblies, which load on demand.</summary>
    [Output] public ITaskItem[] Parts { get; set; } = [];

    public override bool Execute()
    {
        // A part from an earlier build may not exist any more.
        if (Directory.Exists(OutputFolder)) Directory.Delete(OutputFolder, recursive: true);
        Directory.CreateDirectory(OutputFolder);

        using var app = Read();
        var plan = SplitPlan.Make(app);
        var parts = plan.LazyParts.ToList();
        if (parts.Count == 0) return true;
        Startup = [Write(plan, plan.App)];
        Parts = parts.Select(part => Write(plan, part)).ToArray();
        return true;
    }

    private ModuleDefinition Read() => ModuleDefinition.ReadModule(App, new() { InMemory = true });

    private ITaskItem Write(SplitPlan plan, string part)
    {
        var path = Path.GetFullPath(Path.Combine(OutputFolder, part + ".dll"));
        using var copy = Read();
        PartWriter.Write(copy, plan, part, path);
        return new TaskItem(path);
    }
}
