namespace Fibra;

/// <summary>Writes the difference between an element's old and new props.</summary>
internal sealed class PropsWriter(DomBuffer buffer, Action<string> listen, Action<string> warn)
{
    private static readonly IReadOnlyDictionary<string, string> NoStyle = new Dictionary<string, string>();
    private static readonly IReadOnlyDictionary<string, string?> NoAttributes = new Dictionary<string, string?>();
    private static readonly HashSet<string> UrlAttributes = ["href", "src", "action", "formaction", "xlink:href", "data"];

    public void Write(int node, Html.ElementProps? old, Html.ElementProps? props)
    {
        if (ReferenceEquals(old, props)) return;
        WriteAttributes(node, old, props);
        WriteStyle(node, old?.StyleValue?.Values ?? NoStyle, props?.StyleValue?.Values ?? NoStyle);
        if (props?.InnerHtmlValue != old?.InnerHtmlValue) buffer.SetHtml(node, props?.InnerHtmlValue ?? "");
        foreach (var (type, _) in props?.Handlers.Keys ?? []) listen(type);
        if (props?.SubmitAction is not null) listen("submit");
    }

    private void WriteAttributes(int node, Html.ElementProps? old, Html.ElementProps? props)
    {
        var before = old?.Attributes ?? NoAttributes;
        var after = props?.Attributes ?? NoAttributes;
        foreach (var (name, value) in after)
        {
            if (value is null || value == before.GetValueOrDefault(name)) continue;
            if (!IsScriptUrl(name, value))
            {
                buffer.SetAttribute(node, name, value);
                continue;
            }
            warn($"A javascript: URL was blocked in the attribute \"{name}\". Use an event handler instead.");
            buffer.RemoveAttribute(node, name);
        }
        foreach (var (name, value) in before)
            if (value is not null && after.GetValueOrDefault(name) is null) buffer.RemoveAttribute(node, name);
    }

    private void WriteStyle(int node, IReadOnlyDictionary<string, string> old, IReadOnlyDictionary<string, string> style)
    {
        if (ReferenceEquals(old, style)) return;
        // Removals first, because a shorthand such as "margin" covers others.
        foreach (var name in old.Keys)
            if (!style.ContainsKey(name)) buffer.SetStyle(node, name, "");
        foreach (var (name, value) in style)
            if (old.GetValueOrDefault(name) != value) buffer.SetStyle(node, name, value);
    }

    /// <summary>
    /// Writes a form control's value. After its attributes and children, because a type can reset the value, and a
    /// select needs its options.
    /// </summary>
    /// <param name="old">Null for a new element.</param>
    public void WriteControl(int node, ControlState control, ControlState? old)
    {
        WriteDefaults(node, control, old);
        if (control.IsControlled) listen("change");
        RestoreControl(node, control);
    }

    /// <summary>The defaults are what resetting the form goes back to. After mounting, they don't change what is shown.</summary>
    private void WriteDefaults(int node, ControlState control, ControlState? old)
    {
        var isNew = old is null;
        var text = control.DefaultValue ?? (isNew ? control.Value : null);
        if (text is not null && text != old?.DefaultValue) buffer.SetDefaultValue(node, text, isNew);
        var isChecked = control.DefaultChecked ?? (isNew ? control.Checked : null);
        if (isChecked is not null && isChecked != old?.DefaultChecked) buffer.SetDefaultChecked(node, isChecked.Value, isNew);
        if (control.DefaultSelected is { } selected && old?.DefaultSelected?.SequenceEqual(selected) != true) buffer.SetDefaultSelected(node, selected, isNew);
    }

    /// <summary>Makes a controlled control show its value again. The page skips it when it already does.</summary>
    public void RestoreControl(int node, ControlState control)
    {
        if (control.Value is { } value) buffer.SetValue(node, value);
        if (control.Checked is { } isChecked) buffer.SetChecked(node, isChecked);
        if (control.Selected is { } selected) buffer.SetSelected(node, selected);
    }

    /// <summary>Reads the URL as browsers do: they skip leading control characters, and tabs and line breaks anywhere.</summary>
    private static bool IsScriptUrl(string attribute, string value)
    {
        if (!UrlAttributes.Contains(attribute)) return false;
        var url = new string(value.SkipWhile(c => c <= ' ').Where(c => c is not ('\t' or '\r' or '\n')).Take("javascript:".Length).ToArray());
        return url.Equals("javascript:", StringComparison.OrdinalIgnoreCase);
    }
}
