using System.Runtime.ExceptionServices;
using Fibra.Browser;

namespace Fibra.Testing.Pages;

/// <summary>A browser tab in memory, with one root in it.</summary>
internal sealed class Page
{
    private static readonly AsyncLocal<Page?> CurrentPage = new();

    static Page() => Js.Runtime = new PageRuntime();

    private readonly long _start;
    private bool _isActing;

    public Page(TimeProvider time)
    {
        Time = time;
        _start = time.GetTimestamp();
        Document = new(this);
        Window = new(this);
        Events = new(this);
        User = new(this);
        Host = new(this);
        CurrentPage.Value = this;
    }

    /// <summary>The one that Window and Document stand for: whose code is running, or else the latest that the test created.</summary>
    public static Page Current => CurrentPage.Value
        ?? throw new InvalidOperationException("The browser's API needs a page. Create a TestScreen first, and use it in the same test method, or inside screen.Act(…).");

    public TimeProvider Time { get; }
    /// <summary>What performance.now() returns.</summary>
    public double Now => Time.GetElapsedTime(_start).TotalMilliseconds;
    public PageLoop Loop { get; } = new();
    public PageDocument Document { get; }
    public PageWindow Window { get; }
    public PageEvents Events { get; }
    public UserActions User { get; }
    public PageHost Host { get; }

    /// <summary>What the app failed with last.</summary>
    public Exception? Failure { get; private set; }

    /// <summary>Runs code as if it was part of the app, and then everything that it leads to.</summary>
    public void Act(Action action)
    {
        if (_isActing)
        {
            action();
            return;
        }
        var (context, page) = (SynchronizationContext.Current, CurrentPage.Value);
        _isActing = true;
        SynchronizationContext.SetSynchronizationContext(Loop);
        CurrentPage.Value = this;
        try
        {
            action();
            Loop.RunAll();
        }
        finally
        {
            _isActing = false;
            SynchronizationContext.SetSynchronizationContext(context);
            CurrentPage.Value = page;
        }
        ThrowErrors();
    }

    /// <summary>An exception that nothing in the app caught fails the test.</summary>
    private void ThrowErrors()
    {
        var errors = Host.Errors.ToArray();
        Host.Errors.Clear();
        if (errors.Length == 0) return;
        Failure = errors is [var only] ? only : new AggregateException(errors);
        ExceptionDispatchInfo.Throw(Failure);
    }
}
