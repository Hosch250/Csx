using System.Buffers.Binary;
using System.Text;

namespace Csx;

/// <summary>
/// The DOM operations of one commit, in one binary buffer. wwwroot/host.js decodes it; keep the two in step.
/// Integers are 32-bit little-endian. Strings are a byte count followed by UTF-8.
/// </summary>
internal sealed class DomBuffer
{
    /// <summary>The id of the root container. Created nodes start at 1.</summary>
    public const int Container = 0;

    private enum Op : byte { CreateElement = 1, CreateText = 2, SetAttribute = 3, SetHandler = 4, Append = 5 }

    private readonly MemoryStream _stream = new();

    public void CreateElement(int node, string tag) { Write(Op.CreateElement, node); Write(tag); }
    public void CreateText(int node, string text) { Write(Op.CreateText, node); Write(text); }
    public void SetAttribute(int node, string name, string value) { Write(Op.SetAttribute, node); Write(name); Write(value); }
    public void SetHandler(int node, string eventType, int handler) { Write(Op.SetHandler, node); Write(eventType); Write(handler); }
    public void Append(int parent, int child) { Write(Op.Append, parent); Write(child); }

    public byte[] ToArray() => _stream.ToArray();

    private void Write(Op op, int node) { _stream.WriteByte((byte)op); Write(node); }

    private void Write(int value)
    {
        Span<byte> bytes = stackalloc byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(bytes, value);
        _stream.Write(bytes);
    }

    private void Write(string value)
    {
        var bytes = Encoding.UTF8.GetBytes(value);
        Write(bytes.Length);
        _stream.Write(bytes);
    }
}
