using System.Collections.Immutable;

namespace TodoSample;

public sealed record Todo(int Id, string Text, bool IsDone = false);

public enum Filter { All, Active, Completed }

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
