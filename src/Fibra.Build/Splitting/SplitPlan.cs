using Fibra.Compiler;
using Mono.Cecil;

namespace Fibra.Build.Splitting;

/// <summary>
/// Which part of the app each of its types goes to. What only one [Lazy] component needs goes to its part, what several
/// need to a shared one, and the rest stays in the app.
/// </summary>
internal sealed class SplitPlan
{
    private readonly Dictionary<string, string> _parts;

    private SplitPlan(string app, Dictionary<string, string> parts) => (App, _parts) = (app, parts);

    /// <summary>The name of the app's assembly, which is also the part that loads at startup.</summary>
    public string App { get; }
    public IEnumerable<string> LazyParts => _parts.Values.Distinct().Where(part => part != App).OrderBy(part => part, StringComparer.Ordinal);

    /// <summary>Null for the compiler's own types, which every part has a copy of.</summary>
    public string? PartOf(TypeDefinition type)
    {
        var outermost = type.Outermost();
        return ArrayData.IsFor(outermost) || outermost.IsModuleType() ? null : _parts[outermost.FullName];
    }

    public static SplitPlan Make(ModuleDefinition app)
    {
        var name = app.Assembly.Name.Name;
        var uses = app.Types.ToDictionary(type => type.FullName, TypeUses.Of);
        // The classes with the components' code. Nothing else leads from one part to another.
        var components = app.Types.Select(type => (type.FullName, Part: PartOfComponent(type))).Where(c => c.Part is not null).ToDictionary(c => c.FullName, c => c.Part!);
        var needs = components.Keys.ToDictionary(c => c, c => Reach([c], uses, components.Keys.Where(other => other != c)));

        // Types that nothing refers to may be there for reflection.
        var onlyLazy = new HashSet<string>(needs.Values.SelectMany(types => types));
        var kept = app.Types.Where(type => !onlyLazy.Contains(type.FullName) || type == app.EntryPoint?.DeclaringType.Outermost() || HasResource(type)).Select(type => type.FullName);
        var startup = Reach(kept, uses, components.Keys);

        string Choose(TypeDefinition type)
        {
            if (startup.Contains(type.FullName)) return name;
            var users = needs.Where(need => need.Value.Contains(type.FullName)).ToList();
            return users.Count == 1 ? components[users[0].Key] : SplitAssembly.Shared;
        }
        return new(name, app.Types.ToDictionary(type => type.FullName, Choose));
    }

    /// <summary>A .resx file's class asks its own assembly for the texts, and they stay in the app.</summary>
    private static bool HasResource(TypeDefinition type) => type.Module.Resources.Any(resource => resource.Name == type.FullName + ".resources");

    private static string? PartOfComponent(TypeDefinition type) =>
        type.CustomAttributes.FirstOrDefault(a => a.AttributeType.FullName == "Fibra.LazyCodeAttribute")?.ConstructorArguments[0].Value as string;

    /// <summary>The types and all that they need, without the code of other components.</summary>
    private static HashSet<string> Reach(IEnumerable<string> from, Dictionary<string, HashSet<string>> uses, IEnumerable<string> without)
    {
        var ends = new HashSet<string>(without);
        var found = new HashSet<string>();
        var waiting = new Stack<string>(from);
        while (waiting.Count > 0)
        {
            var type = waiting.Pop();
            if (ends.Contains(type) || !found.Add(type)) continue;
            foreach (var used in uses[type]) waiting.Push(used);
        }
        return found;
    }
}
