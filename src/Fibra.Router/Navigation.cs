using Fibra.Browser;

namespace Fibra;

/// <summary>Goes to other addresses of the app. It stays the same object for as long as the Router is there.</summary>
public sealed class Navigation
{
    private readonly RouterHistory _history;

    internal Navigation(RouterHistory history) => _history = history;

    /// <summary>Shows another address. Call it from an event handler or an effect, not while rendering.</summary>
    /// <param name="address">
    /// "/orders" from the app's root, or relative to the current address, such as "?page=2". It throws when that's outside
    /// of the app, so an address from a user can't lead to another site.
    /// </param>
    /// <param name="replace">Takes the place of the current address, so that the back button skips it.</param>
    /// <param name="keepScroll">Stays where the user has scrolled to, for example when only a filter changes.</param>
    public void To(string address, bool replace = false, bool keepScroll = false) => _history.Go(address, replace, keepScroll);

    /// <summary>
    /// Whether Back stays in the app. It's false on the first page, and after coming from another site. Read it when it's
    /// needed, as in an event handler: a component that shows it needs UseAddress too, to render again when it changes.
    /// </summary>
    public bool CanGoBack => _history.Current.Entry.Position > 0;

    /// <summary>Like the browser's button, so it can also leave the app. CanGoBack says whether it would.</summary>
    public void Back() => Window.History.Back();
    public void Forward() => Window.History.Forward();

    internal (Uri Url, Address Address)? Resolve(string link) => _history.Resolve(link);
}
