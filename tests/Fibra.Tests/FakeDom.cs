using System.Buffers.Binary;
using System.Text;
using Fibra.Browser;

namespace Fibra.Tests;

/// <summary>A JavaScript object with only the properties a test gives it. Records the calls made on it.</summary>
internal class FakeObject : IJsObject
{
    public Dictionary<string, object?> Properties { get; init; } = [];
    public List<string> Calls { get; } = [];

    public virtual object? Get(string property) => Properties.GetValueOrDefault(property);
    public virtual void Set(string property, object? value) => Properties[property] = value;

    public Task<object?> GetAsync(string property) => Task.FromResult(Get(property));

    public object? Call(string method, params object?[] arguments)
    {
        Calls.Add($"{method}({string.Join(", ", Js.TrimArguments(arguments))})");
        if (method == "preventDefault") Properties["defaultPrevented"] = true;
        return null;
    }

    public Task<object?> CallAsync(string method, params object?[] arguments) => Task.FromResult(Call(method, arguments));
}

/// <summary>An element or, without a tag, a text node.</summary>
internal sealed class FakeNode : FakeObject
{
    public string Tag { get; init; } = "";
    public bool IsSvg { get; init; }
    public string Text { get; set; } = "";
    public string? InnerHtml { get; set; }
    public bool IsHidden { get; set; }
    public FakeNode? Parent { get; private set; }
    public List<FakeNode> Children { get; } = [];
    public Dictionary<string, string> Attributes { get; } = [];
    public Dictionary<string, string> Style { get; } = [];
    public IReadOnlyList<string> Selected { get; set; } = [];
    public IReadOnlyList<string> DefaultSelected { get; set; } = [];
    public string Value { get => (string?)Get("value") ?? ""; set => Set("value", value); }
    public bool Checked { get => Get("checked") is true; set => Set("checked", value); }

    public void Insert(FakeNode child, FakeNode? before)
    {
        child.Remove();
        var index = before is null ? Children.Count : Children.IndexOf(before);
        if (index < 0) throw new InvalidOperationException("The node to insert before isn't a child of the parent.");
        Children.Insert(index, child);
        child.Parent = this;
    }

    public void Remove()
    {
        Parent?.Children.Remove(this);
        Parent = null;
    }

    public IEnumerable<FakeNode> Descendants => Children.SelectMany(child => child.Descendants.Prepend(child));

    public string InnerText => Tag == "" ? Text : string.Concat(Children.Select(child => child.InnerText));

    /// <summary>What a person sees, as HTML. Style, values and hidden nodes only show where they matter.</summary>
    public string Html
    {
        get
        {
            if (IsHidden) return "";
            if (Tag == "") return Text;
            var attributes = string.Concat(Attributes.Select(a => $" {a.Key}=\"{a.Value}\""));
            if (Style.Count > 0) attributes += $" style=\"{string.Join("; ", Style.Select(s => $"{s.Key}: {s.Value}"))}\"";
            return $"<{Tag}{attributes}>{InnerHtml ?? string.Concat(Children.Select(child => child.Html))}</{Tag}>";
        }
    }
}

/// <summary>Applies commit buffers to fake nodes, like wwwroot/commit.js. The format is in DomBuffer.cs.</summary>
internal sealed class CommitReader(byte[] bytes, Dictionary<int, FakeNode> nodes, HashSet<(int, string)> listeners, List<string> log)
{
    private int _position;

    public void Apply()
    {
        while (_position < bytes.Length)
        {
            var operation = bytes[_position++];
            Apply(operation, Int());
        }
    }

    private void Apply(byte operation, int id)
    {
        switch (operation)
        {
            case 1: nodes[id] = new() { Tag = String() }; Log("create"); break;
            case 2: nodes[id] = new() { Tag = String(), IsSvg = true }; Log("create"); break;
            case 3: nodes[id] = new() { Text = String() }; Log("create"); break;
            case 4: nodes[id].Text = String(); Log("text"); break;
            case 5: nodes[id].Attributes[String()] = String(); Log("attribute"); break;
            case 6: nodes[id].Attributes.Remove(String()); Log("attribute"); break;
            case 7: SetStyle(nodes[id].Style, String(), String()); break;
            case 8: nodes[id].InnerHtml = String(); break;
            case 9: nodes[id].Value = String(); break;
            case 10: nodes[id].Set("defaultValue", String()); Int(); break;
            case 11: nodes[id].Checked = Int() == 1; break;
            case 12: nodes[id].Set("defaultChecked", Int() == 1); Int(); break;
            case 13: nodes[id].Selected = Strings(); break;
            case 14: Insert(nodes[id], nodes[Int()], Int()); break;
            case 15: nodes[id].Remove(); Log("remove"); break;
            case 16: nodes.Remove(id); break;
            case 17: nodes[id].IsHidden = true; break;
            case 18: nodes[id].IsHidden = false; break;
            case 19: listeners.Add((id, String())); break;
            case 20: Log("focus"); break;
            case 21: SetDefaultSelected(nodes[id], Strings(), shows: Int() == 1); break;
            case 22: Reset(nodes[id]); Log("reset"); break;
            default: throw new InvalidDataException($"Unknown operation {operation}.");
        }
    }

    private void Insert(FakeNode parent, FakeNode child, int before)
    {
        Log(child.Parent is null ? "insert" : "move");
        parent.Insert(child, before == DomBuffer.AtEnd ? null : nodes[before]);
    }

    private static void SetDefaultSelected(FakeNode select, string[] values, bool shows)
    {
        select.DefaultSelected = values;
        if (shows) select.Selected = values;
    }

    private static void Reset(FakeNode form)
    {
        foreach (var field in form.Descendants)
        {
            field.Value = (string?)field.Get("defaultValue") ?? "";
            field.Checked = field.Get("defaultChecked") is true;
            field.Selected = field.DefaultSelected;
        }
    }

    private static void SetStyle(Dictionary<string, string> style, string name, string value)
    {
        if (value == "") style.Remove(name);
        else style[name] = value;
    }

    private void Log(string operation) => log.Add(operation);

    private string[] Strings() => Enumerable.Range(0, Int()).Select(_ => String()).ToArray();

    private int Int()
    {
        _position += 4;
        return BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(_position - 4));
    }

    private string String()
    {
        var length = Int();
        _position += length;
        return Encoding.UTF8.GetString(bytes, _position - length, length);
    }
}
