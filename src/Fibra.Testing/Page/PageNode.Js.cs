using Fibra.Browser;

namespace Fibra.Testing;

/// <summary>What components can do with an element through a ref or an event's target.</summary>
internal sealed partial class PageNode
{
    /// <summary>Properties that are true when the attribute is there.</summary>
    private static readonly HashSet<string> Flags = ["disabled", "hidden", "multiple", "open", "readonly", "required", "novalidate", "autofocus"];
    /// <summary>Without a layout, everything has no size and is at the top left.</summary>
    private static readonly string[] Metrics = ["client", "offset", "scroll"];

    public override object? Get(string property)
    {
        switch (property)
        {
            case "tagName" or "nodeName": return Tag == "" ? "#text" : IsSvg ? Tag : Tag.ToUpperInvariant();
            case "localName": return Tag;
            case "nodeType": return Tag == "" ? 3.0 : 1.0;
            case "textContent" or "innerText" or "text": return TextContent;
            case "innerHTML": return HtmlWriter.Inner(this);
            case "outerHTML": return HtmlWriter.Outer(this);
            case "className": return Attribute("class") ?? "";
            case "classList": return new PageClassList(this);
            case "style": return new PageStyle(this);
            case "parentElement" or "parentNode": return Parent;
            case "children": return new PageList(Children.Where(c => c.Tag != ""));
            case "childElementCount": return (double)Children.Count(c => c.Tag != "");
            case "firstElementChild": return Children.FirstOrDefault(c => c.Tag != "");
            case "lastElementChild": return Children.LastOrDefault(c => c.Tag != "");
            case "nextElementSibling": return Parent?.Children.SkipWhile(c => c != this).Skip(1).FirstOrDefault(c => c.Tag != "");
            case "previousElementSibling": return Parent?.Children.TakeWhile(c => c != this).LastOrDefault(c => c.Tag != "");
            case "isConnected": return Top.Tag == "html";
            case "value": return Value;
            case "defaultValue": return DefaultValue ?? "";
            case "checked": return IsChecked;
            case "defaultChecked": return IsDefaultChecked;
            case "selected": return Closest("select")?.SelectedOptions.Contains(this) == true;
            case "selectedOptions": return new PageList(SelectedOptions);
            case "selectedIndex": return SelectedOptions is [var first, ..] ? (double)Options.ToList().IndexOf(first) : -1.0;
            case "options": return new PageList(Options);
            case "files": return Tag == "input" && Type == "file" ? new PageList(Files) : null;
            case "form": return Form;
            case "type" when Tag is "input" or "button": return Type;
            case "selectionStart": return IsTextBox ? (double)Selection.Start : null;
            case "selectionEnd": return IsTextBox ? (double)Selection.End : null;
        }
        if (base.Get(property) is { } set) return set;
        if (Flags.Contains(property.ToLowerInvariant())) return Attributes.ContainsKey(property.ToLowerInvariant());
        if (Metrics.Any(m => property.StartsWith(m, StringComparison.Ordinal))) return 0.0;
        return Attribute(AttributeOf(property));
    }

    public override void Set(string property, object? value)
    {
        switch (property)
        {
            case "value": Value = Js.String(value); break;
            case "checked": IsChecked = Js.Bool(value); break;
            case "selected": _isSelected = Js.Bool(value); break;
            case "selectedIndex": SelectValues(Options.ElementAtOrDefault((int)Js.Number(value)) is { } option ? [option.Value] : []); break;
            case "selectionStart": Selection = ((int)Js.Number(value), Math.Max((int)Js.Number(value), Selection.End)); break;
            case "selectionEnd": Selection = (Math.Min(Selection.Start, (int)Js.Number(value)), (int)Js.Number(value)); break;
            case "textContent" or "innerText":
                foreach (var child in Children.ToList()) child.Remove();
                Insert(new("") { Text = Js.String(value) }, null);
                break;
            case "innerHTML": InnerHtml = Js.String(value); break;
            case var flag when Flags.Contains(flag.ToLowerInvariant()):
                if (Js.Bool(value)) Attributes[flag.ToLowerInvariant()] = "";
                else Attributes.Remove(flag.ToLowerInvariant());
                break;
            case "className" or "id" or "title" or "lang" or "dir" or "role" or "src" or "href" or "tabIndex":
                Attributes[AttributeOf(property)] = value?.ToString() ?? "";
                break;
            default: base.Set(property, value); break;
        }
    }

    private static string AttributeOf(string property) => property switch { "className" => "class", "htmlFor" => "for", _ => property.ToLowerInvariant() };

    protected override object? Invoke(string method, object?[] arguments)
    {
        var user = Page.Current.User;
        var text = arguments.FirstOrDefault() as string ?? "";
        switch (method)
        {
            case "focus": user.Focus(this); return null;
            case "blur": user.Blur(this); return null;
            case "click": user.Activate(this); return null;
            case "select": Selection = (0, Value.Length); return null;
            case "setSelectionRange": Selection = ((int)Js.Number(arguments[0]), (int)Js.Number(arguments[1])); return null;
            case "submit" or "requestSubmit" when Tag == "form": user.Submit(this, arguments.FirstOrDefault() as PageNode); return null;
            case "reset" when Tag == "form": user.Reset(this); return null;
            case "checkValidity" or "reportValidity": return (Tag == "form" ? Fields : [this]).All(field => Validation.IsValid(field));
            case "showModal" or "show" when Tag == "dialog":
                Attributes["open"] = "";
                IsModal = method == "showModal";
                return null;
            case "close" when Tag == "dialog": user.CloseDialog(this); return null;
            case "scrollIntoView" or "scroll" or "scrollTo" or "scrollBy" or "setPointerCapture" or "releasePointerCapture": return null;
            case "getBoundingClientRect" or "getBBox": return new PageObject("DOMRect")
                { ["x"] = 0.0, ["y"] = 0.0, ["top"] = 0.0, ["left"] = 0.0, ["right"] = 0.0, ["bottom"] = 0.0, ["width"] = 0.0, ["height"] = 0.0 };
            case "getComputedTextLength" or "getSubStringLength" when IsSvg: return 0.0;
            case "getAttribute": return Attribute(text);
            case "hasAttribute": return Attributes.ContainsKey(text);
            case "setAttribute": Attributes[text] = Js.String(arguments[1]); return null;
            case "removeAttribute": Attributes.Remove(text); return null;
            case "getAttributeNames": return new PageList(Attributes.Keys);
            case "contains" or "isSameNode": return arguments[0] is PageNode other && (method == "contains" ? other.Path.Contains(this) : other == this);
            case "remove": Remove(); return null;
            case "matches": return Selector.Parse(text).Matches(this);
            case "closest": return Path.FirstOrDefault(Selector.Parse(text).Matches);
            case "querySelector": return Elements.FirstOrDefault(Selector.Parse(text).Matches);
            case "querySelectorAll": return new PageList(Elements.Where(Selector.Parse(text).Matches));
            default: return base.Invoke(method, arguments);
        }
    }
}

/// <summary>element.classList.</summary>
internal sealed class PageClassList(PageNode node) : PageObject("classList")
{
    private List<string> Names => (node.Attribute("class") ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();

    public override object? Get(string property) => property switch { "length" => (double)Names.Count, "value" => node.Attribute("class") ?? "", _ => base.Get(property) };

    protected override object? Invoke(string method, object?[] arguments)
    {
        var names = Names;
        var changed = arguments.OfType<string>().ToList();
        switch (method)
        {
            case "contains": return names.Contains(changed[0]);
            case "item": return names.ElementAtOrDefault((int)Js.Number(arguments[0]));
            case "add": names = names.Union(changed).ToList(); break;
            case "remove": names = names.Except(changed).ToList(); break;
            case "toggle":
                var isOn = arguments.ElementAtOrDefault(1) as bool? ?? !names.Contains(changed[0]);
                names = isOn ? names.Union([changed[0]]).ToList() : names.Except([changed[0]]).ToList();
                node.Attributes["class"] = string.Join(" ", names);
                return isOn;
            default: return base.Invoke(method, arguments);
        }
        node.Attributes["class"] = string.Join(" ", names);
        return null;
    }
}

/// <summary>element.style. Only what the element has itself: a test doesn't load CSS files.</summary>
internal sealed class PageStyle(PageNode node) : PageObject("style")
{
    public override object? Get(string property) => node.Style.GetValueOrDefault(CssName(property)) ?? "";
    public override void Set(string property, object? value) => node.SetStyle(CssName(property), Js.String(value));

    protected override object? Invoke(string method, object?[] arguments)
    {
        var name = Js.String(arguments[0]);
        var old = node.Style.GetValueOrDefault(name) ?? "";
        switch (method)
        {
            case "getPropertyValue": return old;
            case "setProperty": node.SetStyle(name, Js.String(arguments[1])); return null;
            case "removeProperty": node.SetStyle(name, ""); return old;
            default: return base.Invoke(method, arguments);
        }
    }

    /// <summary>"marginTop" is "margin-top".</summary>
    private static string CssName(string property) => string.Concat(property.Select(c => char.IsUpper(c) ? "-" + char.ToLowerInvariant(c) : c.ToString()));
}
