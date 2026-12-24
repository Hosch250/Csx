using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace TodoSample;

public sealed record Todo(int Id, string Text, bool IsDone = false);

public abstract record TodoAction
{
    public sealed record Add(string Text) : TodoAction;
    public sealed record Change(Todo Todo) : TodoAction;
    public sealed record Remove(int Id) : TodoAction;
    public sealed record MarkAll(bool IsDone) : TodoAction;
    public sealed record ClearCompleted : TodoAction;
}

public static class Todos
{
    public static ImmutableList<Todo> Reduce(ImmutableList<Todo> todos, TodoAction action) => action switch
    {
        TodoAction.Add add => todos.Add(new(todos.Select(t => t.Id).DefaultIfEmpty().Max() + 1, add.Text)),
        TodoAction.Change change => todos.ConvertAll(t => t.Id == change.Todo.Id ? change.Todo : t),
        TodoAction.Remove remove => todos.RemoveAll(t => t.Id == remove.Id),
        TodoAction.MarkAll mark => todos.ConvertAll(t => t with { IsDone = mark.IsDone }),
        TodoAction.ClearCompleted => todos.RemoveAll(t => t.IsDone),
        _ => todos,
    };
}

/// <summary>Hooks can live in .cs files too.</summary>
public static class TodoHooks
{
    private const string StorageKey = "csx-todos";

    /// <summary>The list, which is kept in the browser's local storage.</summary>
    public static (ImmutableList<Todo> todos, Action<TodoAction> dispatch) UseTodos()
    {
        var initial = UseMemo(Load, Deps.Once);
        var (todos, dispatch) = UseReducer<ImmutableList<Todo>, TodoAction>(Todos.Reduce, initial);
        UseEffect(() => Window.LocalStorage.SetItem(StorageKey, JsonSerializer.Serialize(todos, TodoJson.Default.ImmutableListTodo)), [todos]);
        return (todos, dispatch);
    }

    /// <summary>The part of the URL after "#", such as "/active".</summary>
    public static string UseHash() => UseSyncExternalStore(ListenToHash, () => Window.Location.Hash.TrimStart('#'));

    private static readonly Func<Action, Action> ListenToHash = changed => Window.Listen("hashchange", _ => changed());

    private static ImmutableList<Todo> Load() => Window.LocalStorage.GetItem(StorageKey) is { } json
        ? JsonSerializer.Deserialize(json, TodoJson.Default.ImmutableListTodo) ?? [] : [];
}

/// <summary>Reads and writes JSON without reflection, which trimming would break.</summary>
[JsonSerializable(typeof(ImmutableList<Todo>))]
internal sealed partial class TodoJson : JsonSerializerContext;
