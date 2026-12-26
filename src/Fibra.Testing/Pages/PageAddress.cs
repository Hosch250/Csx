using Fibra.Browser;

namespace Fibra.Testing.Pages;

/// <summary>window.location. Going to another page only changes the address: the app stays.</summary>
internal sealed class PageAddress : PageObject
{
    private readonly Page _page;
    private readonly List<(Uri Url, object? State)> _entries = [(new("http://localhost/"), null)];
    private int _index;

    public PageAddress(Page page) : base("location")
    {
        _page = page;
        History = new PageHistory(this);
    }

    public PageObject History { get; }
    public int Count => _entries.Count;
    public object? State => _entries[_index].State;
    private Uri Url => _entries[_index].Url;

    public override object? Get(string property) => property switch
    {
        "href" => Url.AbsoluteUri,
        "origin" => Url.GetLeftPart(UriPartial.Authority),
        "protocol" => Url.Scheme + ":",
        "host" => Url.Authority,
        "hostname" => Url.Host,
        "port" => Url.IsDefaultPort ? "" : Url.Port.ToString(System.Globalization.CultureInfo.InvariantCulture),
        "pathname" => Url.AbsolutePath,
        "search" => Url.Query == "?" ? "" : Url.Query,
        "hash" => Url.Fragment == "#" ? "" : Url.Fragment,
        _ => base.Get(property),
    };

    public override void Set(string property, object? value)
    {
        var text = Js.String(value);
        switch (property)
        {
            case "href": Go(text); break;
            case "hash": Go("#" + text.TrimStart('#')); break;
            case "search": Go("?" + text.TrimStart('?')); break;
            case "pathname": Go("/" + text.TrimStart('/')); break;
            default: throw new NotSupportedException($"The page of a test can't change location.{property}. Set the href.");
        }
    }

    protected override object? Invoke(string method, object?[] arguments)
    {
        if (method is not ("assign" or "replace")) return base.Invoke(method, arguments);
        Go(Js.String(arguments[0]), replaces: method == "replace");
        return null;
    }

    /// <summary>What a link does.</summary>
    public void Go(string url, bool replaces = false)
    {
        var old = Url;
        Add(url, null, replaces);
        if (old.Fragment == Url.Fragment) return;
        // A link within the page. Browsers raise both.
        if (old.GetLeftPart(UriPartial.Query) == Url.GetLeftPart(UriPartial.Query)) FireLater("popstate", old);
        FireLater("hashchange", old);
    }

    public void Add(string url, object? state, bool replaces)
    {
        var entry = (new Uri(Url, url), state);
        if (replaces) _entries[_index] = entry;
        else
        {
            _entries.RemoveRange(_index + 1, _entries.Count - _index - 1);
            _entries.Add(entry);
            _index++;
        }
    }

    /// <summary>The back and forward buttons.</summary>
    public void Move(int steps)
    {
        if (_index + steps < 0 || _index + steps >= _entries.Count || steps == 0) return;
        var old = Url;
        _index += steps;
        FireLater("popstate", old);
        if (old.Fragment != Url.Fragment) FireLater("hashchange", old);
    }

    private void FireLater(string type, Uri old) => _page.Loop.Post(() =>
        _page.Events.FireOnWindow(new(type) { ["oldURL"] = old.AbsoluteUri, ["newURL"] = Url.AbsoluteUri, ["state"] = State }));

    /// <summary>window.history.</summary>
    private sealed class PageHistory(PageAddress address) : PageObject("history")
    {
        public override object? Get(string property) => property switch { "length" => (double)address.Count, "state" => address.State, _ => base.Get(property) };

        protected override object? Invoke(string method, object?[] arguments)
        {
            switch (method)
            {
                case "back": address.Move(-1); return null;
                case "forward": address.Move(1); return null;
                case "go": address.Move((int)Js.Number(arguments.FirstOrDefault())); return null;
                case "pushState" or "replaceState":
                    address.Add(arguments.ElementAtOrDefault(2) as string ?? "", arguments[0], replaces: method == "replaceState");
                    return null;
                default: return base.Invoke(method, arguments);
            }
        }
    }
}
