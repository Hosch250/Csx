using Fibra.Browser;

namespace Fibra.Testing;

internal sealed class PageWindow : PageObject
{
    public PageWindow(Page page) : base("window")
    {
        Address = new(page);
        Set("document", page.Document);
        Set("location", Address);
        Set("history", Address.History);
        Set("localStorage", new PageStorage("localStorage"));
        Set("sessionStorage", new PageStorage("sessionStorage"));
        Set("navigator", new PageObject("navigator") { ["language"] = "en-US", ["languages"] = new PageList(["en-US"]), ["onLine"] = true, ["cookieEnabled"] = true, ["userAgent"] = "Fibra.Testing" });
        Set("innerWidth", 1024);
        Set("innerHeight", 768);
        Set("devicePixelRatio", 1);
        Set("isSecureContext", true);
    }

    public PageAddress Address { get; }

    /// <param name="path">Such as "navigator.clipboard.writeText". Objects on the way are created.</param>
    public void Stub(string path, object? value)
    {
        var names = path.Split('.');
        if (names is ["window", .. var rest]) names = rest;
        PageObject target = this;
        for (var i = 0; i < names.Length - 1; i++)
        {
            if (target.Get(names[i]) is not PageObject next) target.Set(names[i], next = new(string.Join('.', names[..(i + 1)])));
            target = next;
        }
        target.Set(names[^1], value);
    }

    public override object? Get(string property) => property == "origin" ? Address.Get(property) : base.Get(property);

    protected override object? Invoke(string method, object?[] arguments) => method switch
    {
        "focus" or "scroll" or "scrollTo" or "scrollBy" => null,
        "matchMedia" => new PageObject("MediaQueryList") { ["matches"] = false, ["media"] = arguments[0] },
        "getComputedStyle" => new PageStyle((PageNode)arguments[0]!),
        _ => base.Invoke(method, arguments),
    };
}

internal sealed class PageDocument : PageObject
{
    private readonly PageNode _html = new("html");
    private readonly PageNode _head = new("head");
    private readonly Page _page;
    private PageNode? _active;

    public PageDocument(Page page) : base("document")
    {
        _page = page;
        _html.Insert(_head, null);
        _html.Insert(Body, null);
        Set("title", "");
        Set("cookie", "");
        Set("readyState", "complete");
        Set("visibilityState", "visible");
        Set("hidden", false);
    }

    public PageNode Body { get; } = new("body");
    /// <summary>The element with the focus, or the body.</summary>
    public PageNode Active { get => _active is { } active && active.Top == _html ? active : Body; set => _active = value; }

    public override object? Get(string property) => property switch
    {
        "body" => Body,
        "head" => _head,
        "documentElement" or "scrollingElement" => _html,
        "activeElement" => Active,
        "location" => _page.Window.Address,
        "forms" => new PageList(_html.Elements.Where(e => e.Tag == "form")),
        "images" => new PageList(_html.Elements.Where(e => e.Tag == "img")),
        _ => base.Get(property),
    };

    protected override object? Invoke(string method, object?[] arguments) => method switch
    {
        "getElementById" => _html.Elements.FirstOrDefault(e => e.Attribute("id") == (string?)arguments[0]),
        "getElementsByName" => new PageList(_html.Elements.Where(e => e.Attribute("name") == (string?)arguments[0])),
        "querySelector" or "querySelectorAll" or "contains" => _html.Call(method, arguments),
        "hasFocus" => true,
        _ => base.Invoke(method, arguments),
    };
}

/// <summary>localStorage or sessionStorage. Each test screen has its own.</summary>
internal sealed class PageStorage(string name) : PageObject(name)
{
    private readonly OrderedDictionary<string, string> _items = [];

    public override object? Get(string property) => property == "length" ? (double)_items.Count : _items.GetValueOrDefault(property);

    protected override object? Invoke(string method, object?[] arguments)
    {
        switch (method)
        {
            case "getItem": return _items.GetValueOrDefault(Js.String(arguments[0]));
            case "key": return _items.Keys.ElementAtOrDefault((int)Js.Number(arguments[0]));
            case "setItem": _items[Js.String(arguments[0])] = Js.String(arguments[1]); return null;
            case "removeItem": _items.Remove(Js.String(arguments[0])); return null;
            case "clear": _items.Clear(); return null;
            default: return base.Invoke(method, arguments);
        }
    }
}
