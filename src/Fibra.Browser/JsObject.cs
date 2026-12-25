namespace Fibra.Browser;

/// <summary>
/// A JavaScript object. Values are null, string, double, bool or IJsObject, in both directions; setters and arguments
/// also accept a <see cref="JsObject"/>. The renderer implements it, and tests can too.
/// </summary>
public interface IJsObject
{
    object? Get(string property);
    void Set(string property, object? value);
    /// <summary>The result of a promise in a property.</summary>
    Task<object?> GetAsync(string property);
    object? Call(string method, params object?[] arguments);
    Task<object?> CallAsync(string method, params object?[] arguments);
}

/// <summary>What the bindings need besides objects. The renderer sets <see cref="Js.Runtime"/>.</summary>
public interface IJsRuntime
{
    /// <summary>A property of globalThis that holds an object, such as "document".</summary>
    IJsObject Global(string name);

    /// <summary>Adds an event listener. Returns the action that removes it.</summary>
    Action Listen(IJsObject target, string eventType, Action<IJsObject> listener, ListenOptions options);

    /// <summary>Calls "setTimeout" or "setInterval". Returns the action that cancels it.</summary>
    Action Schedule(string function, Action callback, double milliseconds);

    /// <summary>Calls "requestAnimationFrame". The callback gets the frame's time. Returns the action that cancels it.</summary>
    Action RequestFrame(Action<double> callback);

    /// <summary>JavaScript's "new". The type is a global one, such as "Intl.NumberFormat".</summary>
    IJsObject New(string type, params object?[] arguments);

    /// <summary>Creates a ResizeObserver or IntersectionObserver. The callback gets the array of entries.</summary>
    IJsObject CreateObserver(string type, Action<IJsObject> callback, double threshold);

    /// <summary>Creates a FormData with a form's fields. The submitter is the button that was used, if any.</summary>
    IJsObject CreateFormData(IJsObject form, IJsObject? submitter);

    /// <summary>Copies the content of a Blob or File.</summary>
    Task<byte[]> ReadBytesAsync(IJsObject blob);
}

/// <summary>Lets generic code create a wrapper without reflection.</summary>
public interface IJsWrapper<TSelf> where TSelf : IJsWrapper<TSelf>
{
    static abstract TSelf Wrap(IJsObject handle);
}

/// <summary>The base of the bindings. Two wrappers are equal when they stand for the same JavaScript object.</summary>
public abstract class JsObject(IJsObject handle)
{
    /// <summary>For members that the bindings don't cover.</summary>
    public IJsObject Handle { get; } = handle;

    /// <summary>Adds an event listener, and returns the action that removes it: a cleanup to return from UseEffect.</summary>
    public Action Listen(string eventType, Action<IJsObject> listener, ListenOptions? options = null) =>
        Js.Runtime.Listen(Handle, eventType, listener, options ?? ListenOptions.None);

    /// <summary>Gives the listener a typed event, as in Listen("keydown", (KeyboardEvent e) => …).</summary>
    /// <inheritdoc cref="Listen(string, Action{IJsObject}, ListenOptions?)"/>
    public Action Listen<E>(string eventType, Action<E> listener, ListenOptions? options = null) where E : IEvent<E> =>
        Listen(eventType, native => listener(E.Read(native)), options);

    /// <summary>The same object with another type, such as element.As&lt;HtmlInputElement&gt;(). It isn't checked.</summary>
    public T As<T>() where T : IJsWrapper<T> => T.Wrap(Handle);

    public override bool Equals(object? obj) => obj is JsObject other && Handle.Equals(other.Handle);
    public override int GetHashCode() => Handle.GetHashCode();
}

/// <summary>A global, looked up at each use, because static fields may be initialized before the runtime is set.</summary>
internal sealed class JsGlobal(string name) : IJsObject
{
    private IJsObject Target => Js.Runtime.Global(name);

    public object? Get(string property) => Target.Get(property);
    public void Set(string property, object? value) => Target.Set(property, value);
    public Task<object?> GetAsync(string property) => Target.GetAsync(property);
    public object? Call(string method, params object?[] arguments) => Target.Call(method, arguments);
    public Task<object?> CallAsync(string method, params object?[] arguments) => Target.CallAsync(method, arguments);
}
