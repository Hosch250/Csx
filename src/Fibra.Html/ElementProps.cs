using Fibra.Browser;

namespace Fibra;

public static partial class Html
{
    /// <summary>What HTML and SVG elements share. Records only what was set, under its DOM name.</summary>
    public abstract partial class ElementProps
    {
        private readonly Dictionary<string, string?> _attributes = [];
        private readonly Dictionary<(string Type, bool Capture), EventBinding> _handlers = [];

        /// <summary>By DOM name. Null means set to nothing, so that a spread can turn an attribute off.</summary>
        internal IReadOnlyDictionary<string, string?> Attributes => _attributes;
        /// <summary>By DOM event type, such as "click". React's onChange has the type "change".</summary>
        internal IReadOnlyDictionary<(string Type, bool Capture), EventBinding> Handlers => _handlers;
        internal Style? StyleValue { get; private set; }
        internal string? InnerHtmlValue { get; private set; }
        internal bool HasAutoFocus { get; private set; }
        internal RefBinding? RefValue { get; private set; }
        internal ControlState Control { get; private protected set; } = ControlState.None;

        public object? key { get; init; }
        public Style? style { init => StyleValue = value ?? StyleValue; }
        public bool? autoFocus { init => HasAutoFocus = value ?? HasAutoFocus; }
        /// <summary>HTML that isn't escaped. Never pass it text from a user (spec 5.5).</summary>
        public InnerHtml? dangerouslySetInnerHTML { init => InnerHtmlValue = value?.__html ?? InnerHtmlValue; }

        /// <summary>data-* and aria-* attributes. Booleans become "true" and "false", as in React; null sets nothing.</summary>
        public object? this[string name] { init => Attribute(name, AttributeText.Of(value)); }

        /// <summary>
        /// {...props}. Sets only what the other props set, over what came before it. The index only tells spreads apart.
        /// </summary>
        public ElementProps? this[int spread]
        {
            init
            {
                if (value is null) return;
                key = value.key ?? key;
                foreach (var (name, text) in value._attributes)
                {
                    _attributes[name] = text;
                    // A URL replaces a function too.
                    if (name is "action" or "formaction") SubmitAction = value.SubmitAction;
                }
                foreach (var (type, handler) in value._handlers) _handlers[type] = handler;
                StyleValue = value.StyleValue ?? StyleValue;
                InnerHtmlValue = value.InnerHtmlValue ?? InnerHtmlValue;
                HasAutoFocus |= value.HasAutoFocus;
                RefValue = value.RefValue ?? RefValue;
                Control = value.Control.Over(Control);
            }
        }

        private protected void Attribute(string name, string? value)
        {
            if (value is not null) _attributes[name] = value;
        }

        private protected void Attribute(string name, double? value) => Attribute(name, AttributeText.Of(value));
        private protected void Attribute(string name, StringOrNumber? value) => Attribute(name, AttributeText.Of(value?.Value));

        /// <summary>Present or absent, such as disabled. False is recorded, because it overrides an earlier true.</summary>
        private protected void Flag(string name, BoolOrString? value)
        {
            if (value is not null) _attributes[name] = value.Value.Value is bool flag ? (flag ? "" : null) : (string?)value.Value.Value;
        }

        private protected void Flag(string name, bool? value)
        {
            if (value is { } flag) _attributes[name] = flag ? "" : null;
        }

        /// <summary>The word "true" or "false", such as draggable.</summary>
        private protected void Word(string name, bool? value) => Attribute(name, AttributeText.Of(value));
        private protected void Word(string name, BoolOrString? value) => Attribute(name, AttributeText.Of(value?.Value));

        private protected void Reference<T>(IRefTarget<T>? target) where T : class, IJsWrapper<T>
        {
            if (target is not null) RefValue = new(target, handle => target.Attach(T.Wrap(handle)));
        }

        private protected void Listen<E>(string type, Handler<E>? handler, bool capture = false) where E : Event, IEvent<E>
        {
            if (EventBinding.Create(handler) is { } binding) _handlers[(type, capture)] = binding;
        }
    }

    public sealed partial class InputProps
    {
        /// <summary>Makes the input controlled: it always shows this value, so change it in onChange.</summary>
        public StringOrNumber? value { init => Control = Control with { Value = AttributeText.Of(value?.Value) ?? Control.Value }; }
        /// <summary>Makes a checkbox or radio button controlled.</summary>
        public bool? @checked { init => Control = Control with { Checked = value ?? Control.Checked }; }
        /// <summary>The first value of an input that keeps its own state.</summary>
        public StringOrNumber? defaultValue { init => Control = Control with { DefaultValue = AttributeText.Of(value?.Value) ?? Control.DefaultValue }; }
        public bool? defaultChecked { init => Control = Control with { DefaultChecked = value ?? Control.DefaultChecked }; }
    }

    public sealed partial class TextareaProps
    {
        /// <inheritdoc cref="InputProps.value"/>
        public StringOrNumber? value { init => Control = Control with { Value = AttributeText.Of(value?.Value) ?? Control.Value }; }
        /// <inheritdoc cref="InputProps.defaultValue"/>
        public StringOrNumber? defaultValue { init => Control = Control with { DefaultValue = AttributeText.Of(value?.Value) ?? Control.DefaultValue }; }
    }

    public sealed partial class SelectProps
    {
        /// <summary>The selected option's value, or a list of them with "multiple". It makes the select controlled.</summary>
        public SelectValue? value { init => Control = Control with { Selected = ToList(value) ?? Control.Selected }; }
        public SelectValue? defaultValue { init => Control = Control with { DefaultSelected = ToList(value) ?? Control.DefaultSelected }; }

        private static IReadOnlyList<string>? ToList(SelectValue? value) => value?.Value switch
        {
            null => null,
            IEnumerable<string> list => list.ToArray(),
            var single => [AttributeText.Of(single)!],
        };
    }
}

/// <summary>What a form control shows. Null means the app didn't set it.</summary>
internal sealed record ControlState
{
    public static readonly ControlState None = new();

    public string? Value { get; init; }
    public bool? Checked { get; init; }
    public IReadOnlyList<string>? Selected { get; init; }
    public string? DefaultValue { get; init; }
    public bool? DefaultChecked { get; init; }
    public IReadOnlyList<string>? DefaultSelected { get; init; }

    public bool IsControlled => Value is not null || Checked is not null || Selected is not null;

    /// <summary>These settings where set, and otherwise the other ones.</summary>
    public ControlState Over(ControlState other) => this == None ? other : new()
    {
        Value = Value ?? other.Value,
        Checked = Checked ?? other.Checked,
        Selected = Selected ?? other.Selected,
        DefaultValue = DefaultValue ?? other.DefaultValue,
        DefaultChecked = DefaultChecked ?? other.DefaultChecked,
        DefaultSelected = DefaultSelected ?? other.DefaultSelected,
    };
}

/// <summary>A ref attribute. <paramref name="Attach"/> gets the element, and returns what to run when it unmounts.</summary>
internal sealed record RefBinding(object Target, Func<IJsObject, Action?> Attach);
