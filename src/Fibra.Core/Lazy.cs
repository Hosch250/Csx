using System.Collections.Concurrent;

namespace Fibra;

/// <summary>
/// Loads the component's code when it first renders (spec 5.11). It must be public, in a library of its own, unless the
/// app is split when it's published.
/// </summary>
[AttributeUsage(AttributeTargets.Class)]
public sealed class LazyAttribute : Attribute;

/// <summary>Generated on the class that apps reach a [Lazy] component through.</summary>
[AttributeUsage(AttributeTargets.Class)]
public sealed class LazyEntryAttribute(string component) : Attribute
{
    /// <summary>The component's name, without its namespace.</summary>
    public string Component { get; } = component;
}

/// <summary>Generated on the class that stands for a [Lazy] component in a project that uses it.</summary>
[AttributeUsage(AttributeTargets.Class)]
public sealed class LazyProxyAttribute : Attribute;

/// <summary>Generated on the class with the body of a [Lazy] component, in an app that is split when it's published.</summary>
[AttributeUsage(AttributeTargets.Class)]
public sealed class LazyCodeAttribute(string assembly) : Attribute
{
    /// <summary>The assembly that publishing moves the class to.</summary>
    public string Assembly { get; } = assembly;
}

/// <summary>Generated on an assembly with [Lazy] components. Fibra.Sdk then leaves it out of the app's startup download.</summary>
[AttributeUsage(AttributeTargets.Assembly)]
public sealed class LazyAssemblyAttribute : Attribute;

/// <summary>An assembly that is loaded on demand, once.</summary>
public sealed class LazyAssembly
{
    private static readonly ConcurrentDictionary<string, LazyAssembly> All = [];

    private readonly string _name;
    private Task? _loading;

    private LazyAssembly(string name) => _name = name;

    /// <summary>Loads an assembly by name. The renderer sets it. Elsewhere, such as in tests, assemblies load by themselves.</summary>
    public static Func<string, Task> Loader { get; set; } = _ => Task.CompletedTask;

    public static LazyAssembly Get(string name) => All.GetOrAdd(name, n => new(n));

    /// <summary>Returns the load in progress or the finished one. After a failure it tries again.</summary>
    public Task LoadAsync()
    {
        if (_loading is null or { IsFaulted: true } or { IsCanceled: true }) _loading = Loader(_name);
        return _loading;
    }
}

/// <summary>Stands for a component whose code may not be loaded yet.</summary>
/// <param name="component">The component's full name, which tells lazy elements apart.</param>
/// <param name="create">Creates the real element. Runs only once the assembly is loaded.</param>
public sealed class LazyElement(string component, LazyAssembly assembly, Func<Element> create, object? key) : Element(key)
{
    public string Component { get; } = component;
    public LazyAssembly Assembly { get; } = assembly;
    public Element CreateElement() => create();
}
