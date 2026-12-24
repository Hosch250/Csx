namespace Csx;

/// <summary>What handlers receive. The values are copied from the browser's event, so they stay valid after an await.</summary>
public abstract record Event
{
    public bool AltKey { get; init; }
    public bool CtrlKey { get; init; }
    public bool MetaKey { get; init; }
    public bool ShiftKey { get; init; }
}

public sealed record MouseEvent : Event
{
    public double ClientX { get; init; }
    public double ClientY { get; init; }
    /// <summary>0 is the main button, 1 the middle one, 2 the secondary one.</summary>
    public int Button { get; init; }
}

public sealed record KeyboardEvent : Event
{
    /// <summary>The key's meaning, such as "a" or "Enter".</summary>
    public string Key { get; init; } = "";
    /// <summary>The physical key, such as "KeyA".</summary>
    public string Code { get; init; } = "";
}

/// <summary>
/// An event handler of any supported shape (spec 5.3). C# converts typed delegates to it, but not lambdas or method
/// groups; those go through <see cref="HandlerOverloads{E}"/>.
/// </summary>
public union Handler<E>(Action?, Action<E>?, Func<Task>?, Func<E, Task>?);

/// <summary>Lets overload resolution pick a lambda's shape. An async lambda binds to a Task overload, never to async void.</summary>
public sealed class HandlerOverloads<E> where E : Event
{
    public Handler<E>? Of(Action? handler) => handler;
    public Handler<E>? Of(Action<E>? handler) => handler;
    public Handler<E>? Of(Func<Task>? handler) => handler;
    public Handler<E>? Of(Func<E, Task>? handler) => handler;
    public Handler<E>? Of(Handler<E>? handler) => handler;
}
