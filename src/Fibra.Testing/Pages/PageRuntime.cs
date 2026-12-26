using Fibra.Browser;

namespace Fibra.Testing.Pages;

/// <summary>Connects Fibra.Browser to the current page. There's one for all tests, which can run at the same time.</summary>
internal sealed class PageRuntime : IJsRuntime
{
    public IJsObject Global(string name) => name switch
    {
        "window" => Page.Current.Window,
        "document" => Page.Current.Document,
        _ => Page.Current.Window.Get(name) as IJsObject ?? throw new NotSupportedException($"The page of a test has no {name}."),
    };

    public Action Listen(IJsObject target, string eventType, Action<IJsObject> listener, ListenOptions options) =>
        Page.Current.Events.Listen(target, eventType, listener, options);

    public Action Schedule(string function, Action callback, double milliseconds)
    {
        var page = Page.Current;
        var due = TimeSpan.FromMilliseconds(Math.Max(milliseconds, 1));
        var isCanceled = false;
        var timer = page.Time.CreateTimer(_ => page.Loop.Post(() => { if (!isCanceled) callback(); }), null, due,
            function == "setInterval" ? due : Timeout.InfiniteTimeSpan);
        return () =>
        {
            isCanceled = true;
            timer.Dispose();
        };
    }

    public Action RequestFrame(Action<double> callback)
    {
        var page = Page.Current;
        return Schedule("setTimeout", () => callback(page.Now), 16);
    }

    /// <summary>A plain object, or what a stub for the type returns.</summary>
    public IJsObject New(string type, params object?[] arguments) =>
        type == "Object" ? new PageObject("object") : Page.Current.Window.Create(type, arguments);

    /// <summary>One that never reports anything, because a page without a layout has no sizes.</summary>
    public IJsObject CreateObserver(string type, Action<IJsObject> callback, double threshold)
    {
        Func<object?[], object?> nothing = _ => null;
        return new PageObject(type) { ["observe"] = nothing, ["unobserve"] = nothing, ["disconnect"] = nothing };
    }

    public IJsObject CreateFormData(IJsObject form, IJsObject? submitter) => PageFormData.Of((PageNode)form, submitter as PageNode);
    public Task<byte[]> ReadBytesAsync(IJsObject blob) => Task.FromResult(((PageBlob)blob).Content.ToArray());
}
