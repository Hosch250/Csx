using Fibra.Testing.Pages;

namespace Fibra.Testing;

/// <summary>
/// A page in memory with a component on it. It uses the same renderer as apps in a browser, so hooks, effects and
/// events work the same way. Two things differ: there's no layout, so every size is 0, and CSS files aren't loaded.
/// <para>
/// The app only runs while the test uses the screen or one of its elements: each action and query first does everything
/// that's waiting, including effects. An exception that the app doesn't catch is thrown there.
/// </para>
/// <para>
/// A new screen is an empty page. Use one instead of Render to prepare something first, such as Window.LocalStorage.
/// </para>
/// </summary>
/// <param name="time">Runs Window.SetTimeout and SetInterval, for tests that don't want to wait.</param>
public sealed class TestScreen(TimeProvider? time = null) : TestQueries, IDisposable
{
    private bool _isDisposed;

    internal Page Page { get; } = new(time ?? TimeProvider.System);
    internal override TestScreen Screen => this;
    internal override PageNode Scope => Page.Document.Body;

    /// <summary>How long FindBy and WaitFor wait. They don't give up while a debugger is attached.</summary>
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(2);

    /// <summary>What the component rendered, without portals. See ToString for the whole page.</summary>
    public string Html
    {
        get
        {
            Settle();
            return HtmlWriter.Inner(Page.Host.Container);
        }
    }

    /// <summary>The element with the focus, or null.</summary>
    public TestElement? Focused
    {
        get
        {
            Settle();
            return Page.Document.Active is var active && active != Page.Document.Body ? new(this, active) : null;
        }
    }

    /// <summary>What the renderer would write to the browser's console.</summary>
    public IReadOnlyList<string> Warnings => Page.Host.Warnings;

    /// <summary>Shows a component. The second time, the same component gets new props and keeps its state.</summary>
    public TestScreen Render(Node? node)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        Page.Act(() => Page.Host.Root.Render(node));
        return this;
    }

    /// <summary>Removes the component, which runs the cleanups of its effects.</summary>
    public void Unmount()
    {
        if (_isDisposed) return;
        _isDisposed = true;
        Page.Act(Page.Host.Root.Unmount);
    }

    /// <summary>Unmounts. Tests only need it when the app does something that outlives them.</summary>
    public void Dispose() => Unmount();

    /// <summary>Presses a key, as <see cref="TestElement.Press"/> does, wherever the focus is.</summary>
    public void Press(string key, bool ctrl = false, bool shift = false, bool alt = false, bool meta = false) =>
        Page.Act(() => Page.User.Press(key, new(ctrl, shift, alt, meta)));

    /// <summary>Runs code as part of the app, such as calling a function that it got from a hook, or using Window.</summary>
    public void Act(Action action) => Page.Act(action);

    /// <summary>Adds a function to the browser that the page of a test doesn't have, or replaces one.</summary>
    /// <param name="path">Such as "navigator.clipboard.writeText" or "window.confirm".</param>
    /// <param name="function">Gets the arguments. It can return null, a string, a number, a bool, or a dictionary for an object.</param>
    public TestScreen Stub(string path, Func<object?[], object?> function) => Stub(path, (object)function);

    /// <summary>The same for a property.</summary>
    public TestScreen Stub(string path, object? value)
    {
        Page.Window.Stub(path, value);
        return this;
    }

    internal void Settle() => Page.Act(() => { });

    /// <summary>The page as HTML, with one element per line.</summary>
    public override string ToString() => HtmlWriter.Pretty(Page.Document.Body.Children.SelectMany(child => child == Page.Host.Container ? child.Children : [child]));
}
