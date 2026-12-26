using System.Text;
using Fibra.Browser;

namespace Fibra.Testing.Pages;

/// <summary>A Blob or File.</summary>
internal sealed class PageBlob(byte[] content, string type) : PageObject("file")
{
    public byte[] Content { get; } = content;

    public override object? Get(string property) => property switch { "size" => (double)Content.Length, "type" => type, _ => base.Get(property) };

    protected override object? Invoke(string method, object?[] arguments)
    {
        if (method == "text") return Encoding.UTF8.GetString(Content);
        if (method != "slice") return base.Invoke(method, arguments);
        var (start, end) = (IndexOf(arguments.ElementAtOrDefault(0), 0), IndexOf(arguments.ElementAtOrDefault(1), Content.Length));
        return new PageBlob(Content[start..Math.Max(start, end)], arguments.ElementAtOrDefault(2) as string ?? "");
    }

    /// <summary>Negative ones count from the end.</summary>
    private int IndexOf(object? argument, int otherwise) => argument is not double index ? otherwise
        : Math.Clamp((int)(index < 0 ? Content.Length + index : index), 0, Content.Length);
}

/// <summary>The fields of a form, as the browser collects them.</summary>
internal sealed class PageFormData : PageObject
{
    private readonly List<(string Name, object Value)> _entries = [];

    private PageFormData() : base("FormData") { }

    public static PageFormData Of(PageNode form, PageNode? submitter)
    {
        var data = new PageFormData();
        foreach (var field in form.Fields)
        {
            if (field.IsDisabled || field.Attribute("name") is not { Length: > 0 } name) continue;
            foreach (var value in ValuesOf(field, isSubmitter: field == submitter)) data._entries.Add((name, value));
        }
        return data;
    }

    private static IEnumerable<object> ValuesOf(PageNode field, bool isSubmitter)
    {
        if (field.Tag == "select") return field.SelectedOptions.Where(option => !option.IsDisabled).Select(option => option.Value);
        if (field.Tag == "button" || field.IsSubmitButton || field.Type is "button" or "reset") return isSubmitter ? [field.Value] : [];
        if (field.IsCheckable) return field.IsChecked ? [field.Value] : [];
        if (field.Type != "file") return [field.Value];
        // The browser adds a file without a name for an empty input.
        return field.Files.Count > 0 ? field.Files : [new PageBlob([], "application/octet-stream") { ["name"] = "" }];
    }

    protected override object? Invoke(string method, object?[] arguments)
    {
        var name = Js.String(arguments[0]);
        var values = _entries.Where(entry => entry.Name == name).Select(entry => entry.Value);
        switch (method)
        {
            case "get": return values.FirstOrDefault();
            case "getAll": return new PageList(values);
            case "has": return values.Any();
            case "append": _entries.Add((name, arguments[1]!)); return null;
            case "set" or "delete":
                _entries.RemoveAll(entry => entry.Name == name);
                if (method == "set") _entries.Add((name, arguments[1]!));
                return null;
            default: return base.Invoke(method, arguments);
        }
    }
}
