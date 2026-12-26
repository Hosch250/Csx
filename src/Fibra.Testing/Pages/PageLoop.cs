using System.Collections.Concurrent;

namespace Fibra.Testing.Pages;

/// <summary>
/// Stands in for the browser's event loop. What the app continues after an await waits here until the test uses the
/// screen again, so the app never runs at the same time as the test.
/// </summary>
internal sealed class PageLoop : SynchronizationContext
{
    private const int MaxTasks = 10_000;

    private readonly ConcurrentQueue<(SendOrPostCallback Callback, object? State)> _tasks = [];

    public override void Post(SendOrPostCallback callback, object? state) => _tasks.Enqueue((callback, state));
    public void Post(Action action) => Post(_ => action(), null);
    public override SynchronizationContext CreateCopy() => this;

    /// <summary>Runs what waits, and what that adds.</summary>
    public void RunAll()
    {
        for (var i = 0; _tasks.TryDequeue(out var task); i++)
        {
            if (i == MaxTasks) throw new InvalidOperationException("The app never stops working. Does an effect set state each time it runs?");
            task.Callback(task.State);
        }
    }
}
