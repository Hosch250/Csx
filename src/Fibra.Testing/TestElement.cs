using Fibra.Browser;
using Fibra.Testing.Pages;
using Fibra.Testing.Queries;

namespace Fibra.Testing;

/// <summary>An element on a <see cref="TestScreen"/>. Its queries only look inside it. It stays the same element when the app renders again.</summary>
public sealed class TestElement : TestQueries, IEquatable<TestElement>
{
    internal TestElement(TestScreen screen, PageNode node) => (Screen, Node) = (screen, node);

    internal override TestScreen Screen { get; }
    internal PageNode Node { get; }
    internal override PageNode Scope => Current;

    /// <summary>The element, once the app has done what's waiting.</summary>
    private PageNode Current
    {
        get
        {
            Screen.Settle();
            return Node;
        }
    }

    /// <summary>All text in it, with white space as a page shows it.</summary>
    public string Text => TextOf.Normalize(Current.TextContent);
    /// <summary>In lower case.</summary>
    public string TagName => Node.Tag;
    /// <summary>What a control holds. For a select, that's the value of the selected option.</summary>
    public string Value => Current.Value;
    /// <summary>The values of all selected options of a select.</summary>
    public IReadOnlyList<string> SelectedValues => [.. Current.SelectedOptions.Select(option => option.Value)];
    /// <summary>Whether a checkbox or radio button is checked.</summary>
    public bool IsChecked => Current.IsChecked;
    /// <summary>Whether it's a disabled control, or in one.</summary>
    public bool IsDisabled => Current.IsDisabled;
    /// <summary>False when something hides it, or when it's no longer on the page. Only what the page itself says counts, not CSS files.</summary>
    public bool IsVisible => IsOnPage && !Visibility.IsHidden(Node);
    /// <summary>False once the app has removed it.</summary>
    public bool IsOnPage => Current.Path.Contains(Screen.Page.Document.Body);
    /// <summary>Whether it has the focus.</summary>
    public bool HasFocus => Current == Screen.Page.Document.Active;
    /// <summary>What it is to a screen reader, as in GetByRole. Null for elements without a meaning, such as a div.</summary>
    public string? Role => Roles.Of(Current);
    /// <summary>What a screen reader calls it, as in GetByRole.</summary>
    public string Name => AccessibleName.Of(Current);
    /// <summary>The element itself, as HTML.</summary>
    public string Html => HtmlWriter.Outer(Current);
    /// <summary>What a ref to it would hold, for anything that's missing here.</summary>
    public HtmlElement Element => new(Node);

    /// <summary>An attribute by its HTML name, such as "class" or "aria-expanded". Null when it isn't there.</summary>
    public string? Attribute(string name) => Current.Attribute(name);

    /// <summary>Clicks, and does what the browser does then, such as checking a checkbox or submitting a form. Disabled controls ignore it.</summary>
    public void Click() => Act(user => user.Click(Node));
    /// <summary>Two clicks and the event for a double click.</summary>
    public void DoubleClick() => Act(user => user.DoubleClick(Node));
    /// <summary>Clicks into a text box and types key by key, after what's already there. A line break is the Enter key.</summary>
    public void Type(string text) => Act(user => user.Type(Node, text));
    /// <summary>Empties a text box.</summary>
    public void Clear() => Act(user => user.Clear(Node));
    /// <summary>Selects exactly these options of a select, by their text or value.</summary>
    public void Select(params string[] options) => Act(user => user.Select(Node, options));
    /// <summary>Chooses files in a file input. <see cref="TestFile"/> creates them.</summary>
    public void Upload(params Browser.File[] files) => Act(user => user.Upload(Node, [.. files.Select(file => (PageBlob)file.Handle)]));
    /// <summary>Moves the mouse over it.</summary>
    public void Hover() => Act(user => user.Hover(Node));
    /// <summary>Moves the mouse away from everything.</summary>
    public void Unhover() => Act(user => user.Hover(null));
    /// <summary>Gives it the focus, if it can have it.</summary>
    public void Focus() => Act(user => user.Focus(Node));
    /// <summary>Takes the focus away from it.</summary>
    public void Blur() => Act(user => user.Blur(Node));

    /// <summary>Focuses it and presses a key.</summary>
    /// <param name="key">As in KeyboardEvent.Key: a character, or a name such as "Enter", "Escape", "Tab" or "ArrowDown".</param>
    public void Press(string key, bool ctrl = false, bool shift = false, bool alt = false, bool meta = false) => Act(user =>
    {
        user.Focus(Node);
        user.Press(key, new(ctrl, shift, alt, meta));
    });

    /// <summary>Fires any other event on it, such as "scroll" or "pointermove".</summary>
    /// <param name="properties">Of the event, by their JavaScript names.</param>
    /// <returns>False when a handler called PreventDefault.</returns>
    public bool Fire(string eventType, IReadOnlyDictionary<string, object?>? properties = null)
    {
        var e = new PageEvent(eventType);
        foreach (var (name, value) in properties ?? new Dictionary<string, object?>()) e.Set(name, value);
        Act(_ => Screen.Page.Events.Fire(Node, e));
        return !e.IsDefaultPrevented;
    }

    private void Act(Action<UserActions> action)
    {
        if (!IsOnPage) throw new InvalidOperationException($"{HtmlWriter.OpenTag(Node)} isn't on the page anymore. Look for it again after the app has changed the page.");
        Screen.Page.Act(() => action(Screen.Page.User));
    }

    /// <summary>Whether they're the same element.</summary>
    public bool Equals(TestElement? other) => other?.Node == Node;
    /// <inheritdoc/>
    public override bool Equals(object? obj) => Equals(obj as TestElement);
    /// <inheritdoc/>
    public override int GetHashCode() => Node.GetHashCode();
    /// <summary>The element as HTML, with one element per line.</summary>
    public override string ToString() => HtmlWriter.Pretty([Node]);
}
