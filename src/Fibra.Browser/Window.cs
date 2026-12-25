namespace Fibra.Browser;

/// <summary>The browser's window. The rest is generated.</summary>
public static partial class Window
{
    public static void Alert(string message) => Handle.Call("alert", message);

    /// <summary>Runs an action later. Returns the action that cancels it: a cleanup to return from UseEffect.</summary>
    public static Action SetTimeout(Action callback, double milliseconds) => Js.Runtime.Schedule("setTimeout", callback, milliseconds);

    /// <summary>Runs an action repeatedly. Returns the action that stops it.</summary>
    public static Action SetInterval(Action callback, double milliseconds) => Js.Runtime.Schedule("setInterval", callback, milliseconds);

    /// <summary>Runs an action before the next paint. Returns the action that cancels it.</summary>
    public static Action RequestAnimationFrame(Action callback) => Js.Runtime.Schedule("requestAnimationFrame", callback, 0);

    /// <summary>Adds an event listener. Returns the action that removes it.</summary>
    public static Action Listen(string eventType, Action<IJsObject> listener) =>
        Js.Runtime.Listen(Js.Runtime.Global("window"), eventType, listener);
}

/// <summary>The page's document. The rest is generated.</summary>
public static partial class Document
{
    /// <summary>Adds an event listener. Returns the action that removes it.</summary>
    public static Action Listen(string eventType, Action<IJsObject> listener) =>
        Js.Runtime.Listen(Js.Runtime.Global("document"), eventType, listener);

    public static DomElement? QuerySelector(string selectors) => Js.NullableWrap<DomElement>(Handle.Call("querySelector", selectors));
    public static IReadOnlyList<DomElement> QuerySelectorAll(string selectors) => Js.List<DomElement>(Handle.Call("querySelectorAll", selectors));
}

public partial class DomElement
{
    public DomElement? QuerySelector(string selectors) => Js.NullableWrap<DomElement>(Handle.Call("querySelector", selectors));
    public IReadOnlyList<DomElement> QuerySelectorAll(string selectors) => Js.List<DomElement>(Handle.Call("querySelectorAll", selectors));
}

public sealed partial class DomTokenList
{
    public void Add(params string[] tokens) => Handle.Call("add", tokens);
    public void Remove(params string[] tokens) => Handle.Call("remove", tokens);
}
