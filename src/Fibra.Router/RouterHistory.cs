using Fibra.Browser;

namespace Fibra;

/// <summary>How the page scrolls once it's shown.</summary>
internal enum ScrollTo { Nothing, Start, OldPosition }

/// <summary>One stay on an address.</summary>
internal sealed record Visit(Uri Url, Address Address, HistoryEntry Entry, ScrollTo Scroll);

/// <summary>The browser's history for one Router. It never changes the address before the app asks for it.</summary>
internal sealed class RouterHistory
{
    private readonly AppUrls _urls = new();
    private readonly ScrollMemory _scroll = new();
    private Action<Visit>? _changed;

    public RouterHistory()
    {
        // With an entry, the page was reloaded, or the user came back from another site.
        var entry = HistoryEntry.FromState(Window.History.State);
        var scroll = entry is not null || Window.Location.Hash != "" ? ScrollTo.OldPosition : ScrollTo.Nothing;
        Current = ReadVisit(entry ?? HistoryEntry.First(), scroll);
    }

    public Visit Current { get; private set; }

    /// <summary>What a link leads to from here, or null when that's outside of the app.</summary>
    public (Uri Url, Address Address)? Resolve(string link) =>
        _urls.Resolve(link, Current.Url) is { } url && _urls.ToAddress(url) is { } address ? (url, address) : null;

    /// <summary>Follows the browser's history until the returned action is called.</summary>
    public Action Listen(Action<Visit> changed)
    {
        _changed = changed;
        StoreEntry();
        Window.History.ScrollRestoration = "manual";
        var stopFollowing = Window.Listen("popstate", _ => Follow());
        var stopSaving = Window.Listen("pagehide", _ => { _scroll.Remember(Current.Entry.Key); _scroll.Save(); });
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
            Window.History.ReplaceState(Current.Entry.ToState(), target.Url.AbsoluteUri);
            Show(new(target.Url, target.Address, Current.Entry, scroll));
            return;
        }
        StoreEntry();
        _scroll.Remember(Current.Entry.Key);
        var entry = Current.Entry.Next();
        Window.History.PushState(entry.ToState(), target.Url.AbsoluteUri);
        Show(new(target.Url, target.Address, entry, scroll));
    }

    /// <summary>Scrolls to where the page was, to the element that the hash names, or to the top.</summary>
    public void ApplyScroll(Visit visit)
    {
        if (visit.Scroll == ScrollTo.Nothing || (visit.Scroll == ScrollTo.OldPosition && _scroll.Restore(visit.Entry.Key))) return;
        if (visit.Address.Hash != "" && Document.GetElementById(visit.Address.Hash) is { } element) element.ScrollIntoView();
        else Window.ScrollTo(0, 0);
    }

    /// <summary>After the back and forward buttons, and after an ordinary link to a hash.</summary>
    private void Follow()
    {
        _scroll.Remember(Current.Entry.Key);
        Show(ReadVisit(HistoryEntry.FromState(Window.History.State) ?? NewEntry(), ScrollTo.OldPosition));
        StoreEntry();
    }

    /// <summary>A link to a hash adds an entry without a state. Where an entry of another script is, nobody knows.</summary>
    private HistoryEntry NewEntry() => Window.History.State is null ? Current.Entry.Next() : HistoryEntry.First();

    private void Show(Visit visit)
    {
        Current = visit;
        _changed?.Invoke(visit);
    }

    private Visit ReadVisit(HistoryEntry entry, ScrollTo scroll)
    {
        var url = new Uri(Window.Location.Href);
        // Outside of the app, the address is one that the app doesn't know, so that it shows its "not found" page.
        return new(url, _urls.ToAddress(url) ?? Address.Parse(url.PathAndQuery + url.Fragment), entry, scroll);
    }

    /// <summary>Not over the state of another script.</summary>
    private void StoreEntry()
    {
        if (Window.History.State is null) Window.History.ReplaceState(Current.Entry.ToState());
    }
}
