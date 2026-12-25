using Fibra.Browser;

namespace Fibra;

/// <summary>Lets a handler's event type create itself from the browser's event.</summary>
public interface IEvent<TSelf> where TSelf : IEvent<TSelf>
{
    static abstract TSelf Read(IJsObject native);
}

/// <summary>
/// What handlers receive (spec 5.3). The values are copied from the browser's event, so they stay valid after an await.
/// Target is the live element.
/// </summary>
public class Event : IEvent<Event>
{
    private readonly IJsObject? _native;

    /// <summary>An event without a browser, for tests.</summary>
    public Event() { }

    private protected Event(IJsObject native) => _native = native;

    static Event IEvent<Event>.Read(IJsObject native) => new(native);

    /// <summary>Such as "click".</summary>
    public string Type { get; internal set; } = "";
    /// <summary>The element that the event happened on.</summary>
    public DomElement? Target => field ??= Js.NullableWrap<DomElement>(_native?.Get("target"));
    /// <summary>The element whose handler is running. It's only set while the handler runs, up to the first await.</summary>
    public DomElement? CurrentTarget { get; internal set; }
    public bool IsDefaultPrevented { get; private set; }
    public bool IsPropagationStopped { get; private set; }

    /// <summary>The browser's own event, for what the bindings don't cover.</summary>
    public IJsObject Native => _native ?? throw new InvalidOperationException("This event didn't come from a browser.");

    /// <summary>Stops what the browser would do next, such as following a link. Call it before the first await.</summary>
    public void PreventDefault()
    {
        IsDefaultPrevented = true;
        _native?.Call("preventDefault");
    }

    /// <summary>Keeps the event from the elements above. Call it before the first await.</summary>
    public void StopPropagation()
    {
        IsPropagationStopped = true;
        _native?.Call("stopPropagation");
    }
}

/// <summary>
/// An event handler of any supported shape (spec 5.3). C# converts typed delegates to it, but not lambdas or method
/// groups; those go through <see cref="HandlerOverloads{E}"/>.
/// </summary>
public union Handler<E>(Action?, Action<E>?, Func<Task>?, Func<E, Task>?);

/// <summary>Lets overload resolution pick a lambda's shape. An async lambda binds to a Task overload, never to async void.</summary>
public sealed class HandlerOverloads<E> where E : Event
{
    internal static readonly HandlerOverloads<E> Instance = new();

    private HandlerOverloads() { }

    public Handler<E>? Of(Action? handler) => handler;
    public Handler<E>? Of(Action<E>? handler) => handler;
    public Handler<E>? Of(Func<Task>? handler) => handler;
    public Handler<E>? Of(Func<E, Task>? handler) => handler;
    public Handler<E>? Of(Handler<E>? handler) => handler;
}

/// <summary>A handler as the renderer needs it: how to read its event, and how to run it. An async one returns its task.</summary>
internal sealed record EventBinding(Type EventType, Func<IJsObject, Event> Read, Func<Event, Task?> Invoke)
{
    /// <summary>Null when there's no handler.</summary>
    public static EventBinding? Create<E>(Handler<E>? handler) where E : Event, IEvent<E>
    {
        Func<Event, Task?>? invoke = handler?.Value switch
        {
            Action run => _ => { run(); return null; },
            Action<E> run => e => { run((E)e); return null; },
            Func<Task> run => _ => run(),
            Func<E, Task> run => e => run((E)e),
            _ => null,
        };
        return invoke is null ? null : new(typeof(E), native => E.Read(native), invoke);
    }
}
