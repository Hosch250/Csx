using Fibra.Testing.Queries;

namespace Fibra.Testing.Pages;

/// <summary>What a person does with the mouse, and what the browser does then.</summary>
internal sealed partial class UserActions(Page page)
{
    private PageNode? _hovered;

    private PageNode Active => page.Document.Active;
    private bool Fire(PageNode target, PageEvent e) => page.Events.Fire(target, e);

    public void Hover(PageNode? node)
    {
        var from = _hovered is { } last && last.Top == page.Document.Body.Top ? last : null;
        if (from == node) return;
        _hovered = node;
        foreach (var kind in new[] { "pointer", "mouse" })
        {
            if (from is not null) Fire(from, new(kind + "out") { ["relatedTarget"] = node });
            if (node is not null) Fire(node, new(kind + "over") { ["relatedTarget"] = from });
        }
    }

    /// <summary>Moves the mouse there and clicks. Nothing happens on a disabled control.</summary>
    /// <param name="detail">How many clicks in a row this is.</param>
    public void Click(PageNode node, int detail = 1)
    {
        Hover(node);
        if (node.IsDisabled) return;
        Fire(node, new("pointerdown") { ["buttons"] = 1 });
        if (Fire(node, new("mousedown") { ["buttons"] = 1, ["detail"] = detail }))
        {
            if (node.IsTextBox) node.Selection = (node.Value.Length, node.Value.Length);
            if (node.Path.FirstOrDefault(IsFocusable) is { } focusable) Focus(focusable);
            else Blur(Active);
        }
        Fire(node, new("pointerup"));
        Fire(node, new("mouseup") { ["detail"] = detail });
        Activate(node, detail);
    }

    public void DoubleClick(PageNode node)
    {
        Click(node);
        if (node.Top != page.Document.Body.Top || node.IsDisabled) return;
        Click(node, detail: 2);
        Fire(node, new("dblclick") { ["detail"] = 2 });
    }

    /// <summary>The click itself, which the keyboard and element.click() cause too.</summary>
    public void Activate(PageNode node, int detail = 0)
    {
        if (node.IsDisabled) return;
        if (node.IsCheckable)
        {
            Toggle(node, detail);
            return;
        }
        if (!Fire(node, NewClick(detail))) return;
        var target = node.Path.FirstOrDefault(e => e.Tag is "button" or "input" or "select" or "textarea" or "a" or "label" or "summary");
        switch (target?.Tag)
        {
            case "button" or "input" when target.Form is { } form:
                if (target.IsSubmitButton) Submit(form, target);
                else if (target.Type == "reset") Reset(form);
                break;
            case "a" when target.Attribute("href") is { } url: page.Window.Address.Go(url); break;
            case "label" when ControlOf(target) is { IsDisabled: false } control:
                if (IsFocusable(control)) Focus(control);
                Activate(control);
                break;
            case "summary" when target.Parent is { Tag: "details" } details: ToggleDetails(details); break;
        }
    }

    /// <summary>Only a click of the mouse has a detail and a pointer, as in browsers.</summary>
    private static PageEvent NewClick(int detail) => new("click") { ["detail"] = detail, ["pointerType"] = detail > 0 ? "mouse" : "" };

    /// <summary>The control that a label is for.</summary>
    public static PageNode? ControlOf(PageNode label) => label.Attribute("for") is { } id
        ? label.Top.Elements.FirstOrDefault(e => e.Attribute("id") == id)
        : label.Elements.FirstOrDefault(e => e.IsField || e.Tag is "meter" or "output" or "progress");

    /// <summary>Handlers of the click already see the new state. Preventing the click undoes it.</summary>
    private void Toggle(PageNode node, int detail)
    {
        var wasChecked = node.IsChecked;
        var other = node.Type != "radio" ? null
            : node.Top.Elements.FirstOrDefault(e => e.IsCheckable && e.IsChecked && e.Type == "radio" && e.Attribute("name") == node.Attribute("name") && e.Form == node.Form);
        node.IsChecked = node.Type == "radio" || !wasChecked;
        if (!Fire(node, NewClick(detail)))
        {
            node.IsChecked = wasChecked;
            other?.IsChecked = true;
        }
        else if (node.IsChecked != wasChecked) FireChange(node);
    }

    private void FireChange(PageNode node)
    {
        Fire(node, new("input"));
        Fire(node, new("change"));
    }

    private void ToggleDetails(PageNode details)
    {
        var isOpen = details.Attributes.Remove("open");
        if (!isOpen) details.Attributes["open"] = "";
        Fire(details, new("toggle") { Bubbles = false, ["oldState"] = isOpen ? "open" : "closed", ["newState"] = isOpen ? "closed" : "open" });
    }

    public void CloseDialog(PageNode dialog)
    {
        if (dialog.Attributes.Remove("open")) Fire(dialog, new("close") { Bubbles = false });
    }

    /// <summary>What Escape does. A handler of "cancel" can keep the dialog open.</summary>
    private void CancelDialog()
    {
        var dialog = page.Document.Body.Elements.LastOrDefault(e => e is { Tag: "dialog", IsModal: true } && e.Attributes.ContainsKey("open"));
        if (dialog is not null && Fire(dialog, new("cancel") { Bubbles = false })) CloseDialog(dialog);
    }

    public void Submit(PageNode form, PageNode? button)
    {
        var skipsChecks = form.Attributes.ContainsKey("novalidate") || button?.Attributes.ContainsKey("formnovalidate") == true;
        var invalid = skipsChecks ? [] : form.Fields.Where(field => !Validation.IsValid(field)).ToList();
        foreach (var field in invalid) Fire(field, new("invalid") { Bubbles = false });
        if (invalid is [var first, ..])
        {
            Focus(first);
            return;
        }

        if (!Fire(form, new("submit") { ["submitter"] = button })) return;
        if ((button?.Attribute("formmethod") ?? form.Attribute("method")) == "dialog")
        {
            if (form.Closest("dialog") is { } dialog) CloseDialog(dialog);
            return;
        }
        var url = button?.Attribute("formaction") ?? form.Attribute("action") ?? throw new InvalidOperationException(
            "Submitting this form would load the page again, and the app would lose its state. Call e.PreventDefault() in onSubmit, or give the form an action.");
        page.Window.Address.Go(url);
    }

    public void Reset(PageNode form)
    {
        if (Fire(form, new("reset"))) form.ResetFields();
    }

    /// <summary>Makes exactly these the selected options, by value or by text.</summary>
    public void Select(PageNode select, string[] options)
    {
        if (select.Tag != "select") throw new InvalidOperationException($"<{select.Tag}> isn't a select.");
        if (options.Length != 1 && !select.Attributes.ContainsKey("multiple")) throw new InvalidOperationException("Only a select with 'multiple' can have more or fewer than one option selected.");
        var values = options.Select(text => select.Options.FirstOrDefault(o => o.Value == text || TextOf.Normalize(o.TextContent) == text)
            ?? throw new InvalidOperationException($"The select has no option \"{text}\". It has: {string.Join(", ", select.Options.Select(o => $"\"{TextOf.Normalize(o.TextContent)}\""))}."))
            .Where(option => !option.IsDisabled).Select(option => option.Value).ToList();
        if (select.IsDisabled || values.Count < options.Length) return;
        Focus(select);
        if (values.ToHashSet().SetEquals(select.SelectedOptions.Select(o => o.Value))) return;
        select.SelectValues(values);
        FireChange(select);
    }

    public void Upload(PageNode input, IReadOnlyList<PageBlob> files)
    {
        if (input.Type != "file" || input.Tag != "input") throw new InvalidOperationException("Files can only be chosen in <input type=\"file\">.");
        if (files.Count > 1 && !input.Attributes.ContainsKey("multiple")) throw new InvalidOperationException("Only a file input with 'multiple' takes more than one file.");
        if (input.IsDisabled) return;
        Focus(input);
        input.Files = files;
        FireChange(input);
    }
}
