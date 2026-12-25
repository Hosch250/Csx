using Fibra.Browser;

namespace Fibra;

/// <summary>
/// Converts between the browser's URLs and the app's addresses. They differ when the app isn't at the root of its site:
/// with &lt;base href="/shop/"&gt; in index.html, "/orders" is https://…/shop/orders.
/// </summary>
internal sealed class AppUrls
{
    private readonly Uri _root;

    public AppUrls()
    {
        var page = new Uri(Window.Location.Href);
        // Not Document.BaseURI: without a base element, that's the page's own address.
        var root = Document.QuerySelector("base[href]") is { } element ? new Uri(page, element.As<HtmlBaseElement>().Href) : new(page, "/");
        _root = new(root, ".");
    }

    /// <summary>The app's address for a URL. Null when the URL is outside of the app.</summary>
    public Address? ToAddress(Uri url)
    {
        if (url.Scheme != _root.Scheme || url.Authority != _root.Authority) return null;
        var rest = url.Query + url.Fragment;
        // "/shop" is the app too.
        if (url.AbsolutePath + "/" == _root.AbsolutePath) return Address.Parse("/" + rest);
        return url.AbsolutePath.StartsWith(_root.AbsolutePath, StringComparison.Ordinal)
            ? Address.Parse(url.AbsolutePath[(_root.AbsolutePath.Length - 1)..] + rest)
            : null;
    }

    /// <summary>What a link leads to. Null when it isn't a URL.</summary>
    /// <param name="link">Relative to the current URL, except that "/" is the app's root.</param>
    public Uri? Resolve(string link, Uri current)
    {
        var isInApp = link.StartsWith('/') && !link.StartsWith("//", StringComparison.Ordinal);
        return Uri.TryCreate(current, isInApp ? _root.AbsolutePath + link[1..] : link, out var url) ? url : null;
    }
}
