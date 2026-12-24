using System.Globalization;

namespace Csx;

/// <summary>
/// The intrinsic elements. Hand-written and tiny for the spike; the real catalog is generated (spec 5.4).
/// Names follow React's DOM names, not C# conventions.
/// </summary>
public static class Html
{
    public static Element div(HtmlProps? props, params Node?[] children) => Create("div", props, children);
    public static Element span(HtmlProps? props, params Node?[] children) => Create("span", props, children);
    public static Element h1(HtmlProps? props, params Node?[] children) => Create("h1", props, children);
    public static Element h2(HtmlProps? props, params Node?[] children) => Create("h2", props, children);
    public static Element h3(HtmlProps? props, params Node?[] children) => Create("h3", props, children);
    public static Element p(HtmlProps? props, params Node?[] children) => Create("p", props, children);
    public static Element button(ButtonProps? props, params Node?[] children) => Create("button", props, children);

    /// <summary>
    /// What a child hole lowers to: Child(expr). A call and not a cast to Node, because a cast from object would compile
    /// and then fail at runtime. Lists are copied, so a lazy query runs here and not later, in the renderer.
    /// </summary>
    public static Node? Child(Node? child) => child?.Value switch
    {
        IEnumerable<Node> list => list.ToArray(),
        IEnumerable<Node?> list => list.ToArray(),
        IEnumerable<Element?> list => list.ToArray(),
        _ => child,
    };

    public static Element ul(HtmlProps? props, params Node?[] children) => Create("ul", props, children);
    public static Element li(HtmlProps? props, params Node?[] children) => Create("li", props, children);
    public static Element section(HtmlProps? props, params Node?[] children) => Create("section", props, children);

    private static IntrinsicElement Create(string tag, HtmlProps? props, Node?[] children) =>
        new(tag, props?.key, props, children);

    // An event attribute lowers to a call on one of these: onClick={x} becomes onClick = Html.onClick.Of(x).
    // A new event needs one line here and one property on HtmlProps.
    public static readonly HandlerOverloads<MouseEvent> onClick = new();
    public static readonly HandlerOverloads<MouseEvent> onDoubleClick = new();
    public static readonly HandlerOverloads<MouseEvent> onMouseDown = new();
    public static readonly HandlerOverloads<MouseEvent> onMouseUp = new();
    public static readonly HandlerOverloads<KeyboardEvent> onKeyDown = new();
    public static readonly HandlerOverloads<KeyboardEvent> onKeyUp = new();

    /// <summary>Attributes every element shares. Records only what was set, under its DOM name.</summary>
    public class HtmlProps
    {
        private readonly Dictionary<string, string> _attributes = [];
        private readonly Dictionary<string, Func<Event, Task?>> _handlers = [];

        public IReadOnlyDictionary<string, string> Attributes => _attributes;
        /// <summary>Handlers by DOM event type, such as "click". An async handler returns its task.</summary>
        public IReadOnlyDictionary<string, Func<Event, Task?>> Handlers => _handlers;

        public object? key { get; init; }

        /// <summary>data-* and aria-* attributes. Booleans become "true" and "false", as in React; null sets nothing.</summary>
        public object? this[string name]
        {
            init => Attribute(name, value switch
            {
                null => null,
                bool flag => flag ? "true" : "false",
                _ => Convert.ToString(value, CultureInfo.InvariantCulture),
            });
        }

        /// <summary>
        /// {...props}. Sets only what the other props set, over what came before it. The index only tells spreads apart.
        /// </summary>
        public HtmlProps? this[int spread]
        {
            init
            {
                if (value is null) return;
                key = value.key ?? key;
                foreach (var (name, text) in value._attributes) _attributes[name] = text;
                foreach (var (type, handler) in value._handlers) _handlers[type] = handler;
            }
        }

        public string? id { init => Attribute("id", value); }
        public string? className { init => Attribute("class", value); }
        public string? title { init => Attribute("title", value); }

        public Handler<MouseEvent>? onClick { init => Listen("click", value); }
        public Handler<MouseEvent>? onDoubleClick { init => Listen("dblclick", value); }
        public Handler<MouseEvent>? onMouseDown { init => Listen("mousedown", value); }
        public Handler<MouseEvent>? onMouseUp { init => Listen("mouseup", value); }
        public Handler<KeyboardEvent>? onKeyDown { init => Listen("keydown", value); }
        public Handler<KeyboardEvent>? onKeyUp { init => Listen("keyup", value); }

        protected void Attribute(string name, string? value)
        {
            if (value is not null) _attributes[name] = value;
        }

        private void Listen<E>(string type, Handler<E>? handler) where E : Event
        {
            Func<Event, Task?>? invoke = handler?.Value switch
            {
                Action run => _ => { run(); return null; },
                Action<E> run => e => { run((E)e); return null; },
                Func<Task> run => _ => run(),
                Func<E, Task> run => e => run((E)e),
                _ => null,
            };
            if (invoke is not null) _handlers[type] = invoke;
        }
    }

    public sealed class ButtonProps : HtmlProps
    {
        public string? type { init => Attribute("type", value); }
        public bool? disabled { init => Attribute("disabled", value is true ? "" : null); }
    }
}
