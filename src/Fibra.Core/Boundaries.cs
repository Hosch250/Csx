namespace Fibra;

/// <summary>Shows a fallback instead of its children after one of them threw (spec 5.6).</summary>
public sealed class ErrorBoundary : Element
{
    private ErrorBoundary(object? key) : base(key) { }

    public required Func<Exception, Action, Node?> Fallback { get; init; }
    public required Action<Exception>? OnError { get; init; }
    public required Children Children { get; init; }

    /// <param name="fallback">Gets the exception, and an action that renders the children again.</param>
    /// <param name="onError">Runs once per caught exception, for logging.</param>
    public static Element Create(
        Func<Exception, Action, Node?> fallback, Action<Exception>? onError = null, Children children = default, object? key = null) =>
        new ErrorBoundary(key) { Fallback = fallback, OnError = onError, Children = children };
}

/// <summary>Shows a fallback while the code of a [Lazy] component below it loads (spec 5.11).</summary>
public sealed class Suspense : Element
{
    private Suspense(object? key) : base(key) { }

    public required Node? Fallback { get; init; }
    public required Children Children { get; init; }

    public static Element Create(Node? fallback = null, Children children = default, object? key = null) =>
        new Suspense(key) { Fallback = fallback, Children = children };
}
