using Fibra.Testing.Queries;

namespace Fibra.Testing.Pages;

/// <summary>The keys that are held down.</summary>
internal readonly record struct Modifiers(bool Ctrl = false, bool Shift = false, bool Alt = false, bool Meta = false);

/// <summary>The keyboard and the focus.</summary>
internal sealed partial class UserActions
{
    /// <summary>These have pickers or parts, so a person doesn't type their value letter by letter.</summary>
    private static readonly HashSet<string> TypedAtOnce = ["date", "time", "datetime-local", "month", "week", "color", "range"];

    public static bool IsFocusable(PageNode node) => !node.IsDisabled
        && ((node.IsField && node.Type != "hidden") || node.Tag == "summary" || (node.Tag == "a" && node.Attributes.ContainsKey("href"))
            || node.Attributes.ContainsKey("tabindex") || node.Attribute("contenteditable") is "" or "true");

    public void Focus(PageNode node)
    {
        var from = Active;
        if (from == node || !IsFocusable(node)) return;
        Leave(from, to: node);
        page.Document.Active = node;
        Fire(node, new("focus") { Bubbles = false, ["relatedTarget"] = from });
        Fire(node, new("focusin") { ["relatedTarget"] = from });
    }

    public void Blur(PageNode node)
    {
        if (Active != node || node == page.Document.Body) return;
        Leave(node, to: null);
    }

    private void Leave(PageNode node, PageNode? to)
    {
        if (node == page.Document.Body) return;
        page.Document.Active = page.Document.Body;
        Fire(node, new("blur") { Bubbles = false, ["relatedTarget"] = to });
        Fire(node, new("focusout") { ["relatedTarget"] = to });
    }

    /// <summary>Clicks into a text box and types where the caret is then: at the end, unless the app moves it. The keys go to whatever has the focus, as they do on a real page.</summary>
    public void Type(PageNode node, string text)
    {
        if (!node.IsTextBox) throw new InvalidOperationException($"{HtmlWriter.OpenTag(node)} isn't a text box, so nothing can be typed into it.");
        if (node.IsDisabled) return;
        Click(node);
        if (TypedAtOnce.Contains(node.Type))
        {
            node.Value = text;
            FireChange(node);
            return;
        }
        foreach (var c in text) Press(c == '\n' ? "Enter" : c.ToString(), default);
    }

    public void Clear(PageNode node)
    {
        if (!node.IsTextBox) throw new InvalidOperationException($"{HtmlWriter.OpenTag(node)} isn't a text box, so it can't be cleared.");
        if (node.IsDisabled || node.Value == "") return;
        Focus(node);
        node.Selection = (0, node.Value.Length);
        Replace(node, "", "deleteContentBackward");
    }

    public void Press(string key, Modifiers modifiers)
    {
        var target = Active;
        if (Fire(target, KeyEvent("keydown", key, modifiers))) DoDefault(target, key, modifiers);
        var isSpace = key == " " && Active == target;
        if (Fire(Active, KeyEvent("keyup", key, modifiers)) && isSpace && (target.Tag is "button" or "summary" || target.IsCheckable || target.IsSubmitButton)) Activate(target);
    }

    private static PageEvent KeyEvent(string type, string key, Modifiers modifiers) => new(type)
    {
        ["key"] = key,
        ["code"] = key switch
        {
            " " => "Space",
            [>= 'a' and <= 'z' or >= 'A' and <= 'Z'] => "Key" + key.ToUpperInvariant(),
            [>= '0' and <= '9'] => "Digit" + key,
            _ => key,
        },
        ["ctrlKey"] = modifiers.Ctrl, ["shiftKey"] = modifiers.Shift, ["altKey"] = modifiers.Alt, ["metaKey"] = modifiers.Meta,
    };

    /// <summary>What the browser does when no handler prevented the key.</summary>
    private void DoDefault(PageNode target, string key, Modifiers modifiers)
    {
        if (key == "Tab")
        {
            FocusNext(isBackward: modifiers.Shift);
            return;
        }
        if (key == "Escape")
        {
            CancelDialog();
            return;
        }
        var isShortcut = modifiers.Ctrl || modifiers.Alt || modifiers.Meta;
        if (key == "Enter") PressEnter(target, modifiers);
        else if (!target.IsTextBox) return;
        else if (key is "a" && isShortcut) target.Selection = (0, target.Value.Length);
        else if (key is "Backspace" or "Delete") Delete(target, isBackward: key == "Backspace");
        else if (key.Length == 1 && !isShortcut && Fire(target, KeyEvent("keypress", key, modifiers))) Replace(target, key, "insertText");
    }

    private void PressEnter(PageNode target, Modifiers modifiers)
    {
        if (!Fire(target, KeyEvent("keypress", "Enter", modifiers))) return;
        if (target.Tag == "textarea") Replace(target, "\n", "insertLineBreak");
        else if (target.Tag is "button" or "a" or "summary" || target.IsSubmitButton) Activate(target);
        else if (target is { Tag: "input", Form: { } form }) SubmitByEnter(form);
    }

    /// <summary>Like a click on the first submit button. Without one, only a form with a single text box is submitted.</summary>
    private void SubmitByEnter(PageNode form)
    {
        if (form.Fields.FirstOrDefault(field => field.IsSubmitButton) is { } button) Activate(button);
        else if (form.Fields.Count(field => field.IsTextBox) == 1) Submit(form, null);
    }

    private void FocusNext(bool isBackward)
    {
        var stops = page.Document.Body.Elements.Where(e => IsFocusable(e) && e.Attribute("tabindex") != "-1" && !Visibility.IsHidden(e)).ToList();
        if (stops.Count == 0) return;
        var current = stops.IndexOf(Active);
        var next = isBackward ? (current <= 0 ? stops.Count : current) - 1 : (current + 1) % stops.Count;
        Focus(stops[next]);
    }

    private void Delete(PageNode box, bool isBackward)
    {
        var (start, end) = SelectionOf(box);
        if (start == end) (start, end) = isBackward ? (Math.Max(0, start - 1), end) : (start, Math.Min(box.Value.Length, end + 1));
        if (start == end) return;
        box.Selection = (start, end);
        Replace(box, "", isBackward ? "deleteContentBackward" : "deleteContentForward");
    }

    /// <summary>Puts text in place of what's selected.</summary>
    private void Replace(PageNode box, string text, string inputType)
    {
        if (box.Attributes.ContainsKey("readonly")) return;
        var data = text == "" ? null : text;
        if (!Fire(box, new("beforeinput") { ["data"] = data, ["inputType"] = inputType })) return;
        var (start, end) = SelectionOf(box);
        var value = box.Value[..start] + text + box.Value[end..];
        if (text != "" && int.TryParse(box.Attribute("maxlength"), out var max) && value.Length > max) return;
        box.Value = value;
        box.Selection = (start + text.Length, start + text.Length);
        Fire(box, new("input") { ["data"] = data, ["inputType"] = inputType });
    }

    private static (int Start, int End) SelectionOf(PageNode box) =>
        (Math.Min(box.Selection.Start, box.Value.Length), Math.Min(box.Selection.End, box.Value.Length));
}
