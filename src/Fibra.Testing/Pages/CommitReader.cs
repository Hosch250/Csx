using System.Buffers.Binary;
using System.Text;

namespace Fibra.Testing.Pages;

/// <summary>Applies the operations of a commit. Like wwwroot/commit.js in Fibra.Dom; the format is in DomBuffer.cs.</summary>
internal sealed class CommitReader(byte[] bytes, Dictionary<int, PageNode> nodes, Action<int, PageNode> add, HashSet<string> eventTypes, List<PageNode> focused)
{
    private int _position;

    public void Apply()
    {
        while (_position < bytes.Length)
        {
            var operation = bytes[_position++];
            var id = Int();
            if (operation <= 3) Create(operation, id);
            else if (operation <= 8) ApplyContent(operation, nodes[id]);
            else if (operation is <= 13 or 21 or 22) ApplyControl(operation, nodes[id]);
            else ApplyTree(operation, id);
        }
    }

    private void Create(byte operation, int id) => add(id, operation switch
    {
        1 => new(String()),
        2 => new(String()) { IsSvg = true },
        _ => new("") { Text = String() },
    });

    private void ApplyContent(byte operation, PageNode node)
    {
        switch (operation)
        {
            case 4: node.Text = String(); break;
            case 5: node.Attributes[String()] = String(); break;
            case 6: node.Attributes.Remove(String()); break;
            case 7: node.SetStyle(String(), String()); break;
            case 8: node.InnerHtml = String(); break;
        }
    }

    private void ApplyControl(byte operation, PageNode node)
    {
        switch (operation)
        {
            case 9: node.ShowValue(String()); break;
            case 10: node.SetDefaultValue(String(), shows: Int() == 1); break;
            case 11: node.IsChecked = Int() == 1; break;
            case 12: node.SetDefaultChecked(Int() == 1, shows: Int() == 1); break;
            case 13: node.SelectValues(Strings()); break;
            case 21: node.SetDefaultSelected(Strings(), shows: Int() == 1); break;
            case 22: node.ResetFields(); break;
        }
    }

    private void ApplyTree(byte operation, int id)
    {
        switch (operation)
        {
            case 14: nodes[id].Insert(nodes[Int()], Int() is not DomBuffer.AtEnd and var before ? nodes[before] : null); break;
            case 15: nodes[id].Remove(); break;
            case 16: nodes.Remove(id); break;
            case 17: nodes[id].IsHeldBack = true; break;
            case 18: nodes[id].IsHeldBack = false; break;
            case 19: eventTypes.Add(String()); break;
            case 20: focused.Add(nodes[id]); break;
            default: throw new InvalidDataException($"Unknown operation {operation}.");
        }
    }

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

    private string[] Strings() => [.. Enumerable.Range(0, Int()).Select(_ => String())];
}
