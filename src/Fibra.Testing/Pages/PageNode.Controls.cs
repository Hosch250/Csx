using System.Globalization;

namespace Fibra.Testing.Pages;

/// <summary>What a form control holds. Until the user or the app changes it, a control shows its default.</summary>
internal sealed partial class PageNode
{
    private static readonly HashSet<string> TextlessTypes = ["checkbox", "radio", "file", "button", "submit", "reset", "image", "hidden"];
    private static readonly HashSet<string> SubmitTypes = ["submit", "image"];

    private string? _value;
    private string? _defaultValue;
    private bool? _isChecked;
    private bool? _isSelected;

    /// <summary>An input's or button's type in lower case.</summary>
    public string Type => Attribute("type")?.ToLowerInvariant() ?? (Tag switch { "button" => "submit", "input" => "text", _ => "" });
    public bool IsTextBox => Tag == "textarea" || (Tag == "input" && !TextlessTypes.Contains(Type));
    public bool IsCheckable => Tag == "input" && Type is "checkbox" or "radio";
    public bool IsSubmitButton => Tag is "button" or "input" && SubmitTypes.Contains(Type);
    public bool IsField => Tag is "input" or "select" or "textarea" or "button";
    /// <summary>Whether it's a disabled control, or in one. A disabled fieldset only disables the controls in it.</summary>
    public bool IsDisabled => Path.FirstOrDefault(node => node.IsField || node.Tag is "option" or "optgroup") is { } control
        && control.Path.Any(node => node.Attributes.ContainsKey("disabled") && (node == control || node.Tag is "fieldset" or "select" or "optgroup"));

    public string? DefaultValue => _defaultValue;
    public IReadOnlyList<PageBlob> Files { get; set; } = [];
    /// <summary>What's selected in a text box, or where the caret is.</summary>
    public (int Start, int End) Selection { get; set; }

    public string Value
    {
        get => Tag switch
        {
            "select" => SelectedOptions is [var first, ..] ? first.Value : "",
            "option" => Attribute("value") ?? TextContent.Trim(),
            _ => _value ?? _defaultValue ?? Attribute("value") ?? (IsCheckable ? "on" : ""),
        };
        set
        {
            if (Tag == "select") SelectValues([value]);
            else _value = value;
            Selection = (value.Length, value.Length);
        }
    }

    public bool IsChecked
    {
        get => _isChecked ?? IsDefaultChecked;
        set
        {
            _isChecked = value;
            if (!value || Type != "radio" || Attribute("name") is not { } name) return;
            foreach (var other in Top.Elements.Where(e => e != this && e.IsCheckable && e.Type == "radio" && e.Attribute("name") == name && e.Form == Form))
                other._isChecked = false;
        }
    }

    public bool IsDefaultChecked { get; private set; }
    private bool IsDefaultSelected { get; set; }

    public IEnumerable<PageNode> Options => Elements.Where(e => e.Tag == "option");

    public IReadOnlyList<PageNode> SelectedOptions
    {
        get
        {
            var selected = Options.Where(option => option._isSelected ?? option.IsDefaultSelected).ToList();
            if (Attributes.ContainsKey("multiple")) return selected;
            // A drop-down always shows one.
            return (selected.LastOrDefault() ?? Options.FirstOrDefault(option => !option.IsDisabled)) is { } shown ? [shown] : [];
        }
    }

    /// <summary>The form that it belongs to, which it can also name by id.</summary>
    public PageNode? Form => Attribute("form") is { } id ? Top.Elements.FirstOrDefault(e => e.Tag == "form" && e.Attribute("id") == id) : Closest("form");
    public IEnumerable<PageNode> Fields => Top.Elements.Where(e => e.IsField && e.Form == this);

    /// <summary>A controlled value. The caret stays when it's the same, and "1." stays while typing "1.5" into a number input.</summary>
    public void ShowValue(string value)
    {
        if (Value == value || (Type == "number" && double.TryParse(Value, CultureInfo.InvariantCulture, out var shown)
            && double.TryParse(value, CultureInfo.InvariantCulture, out var number) && shown == number)) return;
        Value = value;
    }

    public void SelectValues(IReadOnlyCollection<string> values)
    {
        foreach (var option in Options) option._isSelected = values.Contains(option.Value);
    }

    /// <param name="shows">Whether the control shows its default. Otherwise it keeps what it has.</param>
    public void SetDefaultValue(string value, bool shows)
    {
        var shown = Value;
        _defaultValue = value;
        if (!shows && Value != shown) _value = shown;
    }

    /// <inheritdoc cref="SetDefaultValue"/>
    public void SetDefaultChecked(bool value, bool shows)
    {
        var shown = IsChecked;
        IsDefaultChecked = value;
        if (!shows && IsChecked != shown) _isChecked = shown;
    }

    /// <inheritdoc cref="SetDefaultValue"/>
    public void SetDefaultSelected(IReadOnlyCollection<string> values, bool shows)
    {
        var shown = shows ? values : [.. SelectedOptions.Select(option => option.Value)];
        foreach (var option in Options) option.IsDefaultSelected = values.Contains(option.Value);
        SelectValues(shown);
    }

    /// <summary>What resetting a form does.</summary>
    public void ResetFields()
    {
        foreach (var field in Fields.ToList())
        {
            field._value = null;
            field._isChecked = null;
            field.Files = [];
            foreach (var option in field.Options) option._isSelected = null;
        }
    }
}
