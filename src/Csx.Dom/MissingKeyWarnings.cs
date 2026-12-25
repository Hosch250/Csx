using System.Diagnostics.CodeAnalysis;

namespace Csx;

/// <summary>Warns about lists of elements without keys. CSX1201 doesn't see all of them, such as "items.Select(ToRow)".</summary>
internal sealed class MissingKeyWarnings(Root root)
{
    /// <summary>Whether the app has the code. Csx.Sdk.targets turns it off for Release builds, and publishing then removes it.</summary>
    [FeatureSwitchDefinition("Csx.MissingKeyWarnings")]
    private static bool IsEnabled { get; } = !AppContext.TryGetSwitch("Csx.MissingKeyWarnings", out var isEnabled) || isEnabled;

    /// <summary>Whether .NET's application environment is "Development". Tests have none, and get the warnings.</summary>
    public static bool IsDevelopment { get; set; } = true;

    /// <summary>One warning for each kind of element in each component, and not one for every item and render.</summary>
    private readonly HashSet<(Type? Component, object Element)> _reported = [];

    public void Check(Fiber parent, IReadOnlyList<Node?> list)
    {
        if (!IsEnabled || !IsDevelopment) return;

        // As in React, text needs no key.
        if (list.Select(node => node?.Value).OfType<Element>().FirstOrDefault(element => element.Key is null) is not { } element) return;

        var component = ComponentOf(parent);
        if (!_reported.Add((component, TypeOf(element)))) return;

        var place = component is null ? "" : $" in <{NameOf(component)}>";
        root.Warn($"A list{place} has a <{NameOf(TypeOf(element))}> without a key. Give each element a key that belongs to its item, " +
            "such as key={item.Id}, or state can end up with the wrong item when the list changes.");
    }

    private static Type? ComponentOf(Fiber? fiber)
    {
        while (fiber is not null && (fiber.Kind != FiberKind.Component || fiber.Type is Type type && type == typeof(Fragment))) fiber = fiber.Parent;
        return fiber?.Type as Type;
    }

    private static object TypeOf(Element element) => element switch
    {
        IntrinsicElement intrinsic => intrinsic.Tag,
        ComponentElement component => component.ComponentType,
        LazyElement lazy => lazy.Component,
        _ => element.GetType(),
    };

    private static string NameOf(object type) => type is Type { Name: var name } ? name.Split('`')[0] : type.ToString()!;
}
