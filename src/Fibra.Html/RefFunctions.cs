using System.Runtime.CompilerServices;

namespace Fibra;

/// <summary>Lets overload resolution pick a function's shape, like <see cref="HandlerOverloads{E}"/>.</summary>
public sealed class RefOverloads<T> where T : class
{
    internal static readonly RefOverloads<T> Instance = new();

    private RefOverloads() { }

    /// <remarks>Goes first, because a null fits every overload.</remarks>
    [OverloadResolutionPriority(1)]
    public IRefTarget<T>? Of(IRefTarget<T>? target) => target;
    /// <summary>Gets the element when it mounts, and null when it unmounts.</summary>
    public IRefTarget<T>? Of(Action<T?>? function) => function is null ? null : new RefFunction<T>(function);
    /// <summary>Gets the element when it mounts, and returns what to run when it unmounts.</summary>
    public IRefTarget<T>? Of(Func<T, Action?>? function) => function is null ? null : new RefFunctionWithCleanup<T>(function);
}

// Records, because the renderer compares them: the same function isn't called again.

internal sealed record RefFunction<T>(Action<T?> Function) : IRefTarget<T> where T : class
{
    public Action? Attach(T value)
    {
        Function(value);
        return () => Function(null);
    }
}

internal sealed record RefFunctionWithCleanup<T>(Func<T, Action?> Function) : IRefTarget<T> where T : class
{
    public Action? Attach(T value) => Function(value);
}
