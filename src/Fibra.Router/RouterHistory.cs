using Fibra.Browser;

namespace Fibra;

/// <summary>How the page scrolls once it's shown.</summary>
internal enum ScrollTo { Nothing, Start, OldPosition }

/// <summary>One stay on an address.</summary>
/// <param name="Key">Tells entries of the browser's history apart. The browser keeps it as the entry's state.</param>
internal sealed record Visit(Uri Url, Address Address, string Key, ScrollTo Scroll);

/// <summary>The browser's history for one Router. It never changes the address before the app asks for it.</summary>
internal sealed class RouterHistory
{
    private readonly AppUrls _urls = new();
    private readonly ScrollMemory _scroll = new();
    private Action<Visit>? _changed;

    public RouterHistory()
    {
        // With a key, the page was reloaded, or the user came back from another site.
        var isReturn = Window.History.State is string;
        Current = ReadVisit(isReturn || Window.Location.Hash != "" ? ScrollTo.OldPosition : ScrollTo.Nothing);
    }

    public Visit Current { get; private set; }

    /// <summary>What a link leads to from here, or null when that's outside of the app.</summary>
    public (Uri Url, Address Address)? Resolve(string link) =>
        _urls.Resolve(link, Current.Url) is { } url && _urls.ToAddress(url) is { } address ? (url, address) : null;

    /// <summary>Follows the browser's history until the returned action is called.</summary>
    public Action Listen(Action<Visit> changed)
    {
        _changed = changed;
        StoreKey();
        Window.History.ScrollRestoration = "manual";
        var stopFollowing = Window.Listen("popstate", _ => Follow());
        var stopSaving = Window.Listen("pagehide", _ => { _scroll.Remember(Current.Key); _scroll.Save(); });
        // An effect of a component may already have gone somewhere else.
        changed(Current);
        return () =>
        {
            stopFollowing();
            stopSaving();
            Window.History.ScrollRestoration = "auto";
            _changed = null;
        };
    }

    public void Go(string link, bool replace, bool keepScroll)
    {
        if (Resolve(link) is not { } target)
            throw new ArgumentException($"'{link}' is outside of the app. To leave the app, set Window.Location.Href.", nameof(link));
        var scroll = keepScroll ? ScrollTo.Nothing : ScrollTo.Start;
        // Like the browser, which adds no entry for a link to the same address.
        if (replace || target.Url.AbsoluteUri == Current.Url.AbsoluteUri)
        {
            Window.History.ReplaceState(Current.Key, target.Url.AbsoluteUri);
            Show(new(target.Url, target.Address, Current.Key, scroll));
            return;
        }
        StoreKey();
        _scroll.Remember(Current.Key);
        var key = NewKey();
        Window.History.PushState(key, target.Url.AbsoluteUri);
        Show(new(target.Url, target.Address, key, scroll));
    }

    /// <summary>Scrolls to where the page was, to the element that the hash names, or to the top.</summary>
    public void ApplyScroll(Visit visit)
    {
        if (visit.Scroll == ScrollTo.Nothing || (visit.Scroll == ScrollTo.OldPosition && _scroll.Restore(visit.Key))) return;
        if (visit.Address.Hash != "" && Document.GetElementById(visit.Address.Hash) is { } element) element.ScrollIntoView();
        else Window.ScrollTo(0, 0);
    }

    /// <summary>After the back and forward buttons, and after an ordinary link to a hash.</summary>
    private void Follow()
    {
        _scroll.Remember(Current.Key);
        var visit = ReadVisit(ScrollTo.OldPosition);
        Show(visit);
        StoreKey();
    }

    private void Show(Visit visit)
    {
        Current = visit;
        _changed?.Invoke(visit);
    }

    private Visit ReadVisit(ScrollTo scroll)
    {
        var url = new Uri(Window.Location.Href);
        // Outside of the app, the address is one that the app doesn't know, so that it shows its "not found" page.
        return new(url, _urls.ToAddress(url) ?? Address.Parse(url.PathAndQuery + url.Fragment), Window.History.State as string ?? NewKey(), scroll);
    }

    /// <summary>Not over the state of another script.</summary>
    private void StoreKey()
    {
        if (Window.History.State is null) Window.History.ReplaceState(Current.Key);
    }

    private static string NewKey() => Guid.NewGuid().ToString("N");
}
