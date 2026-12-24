using System.Buffers.Binary;
using System.Text;

namespace Csx.Tests;

/// <summary>Records what a root does, so the renderer can be tested without a browser.</summary>
internal sealed class FakeHost : IDomHost
{
    /// <summary>Each commit's buffer, decoded as text.</summary>
    public List<string> Commits { get; } = [];
    public List<Exception> Errors { get; } = [];
    public int Scheduled { get; private set; }

    /// <summary>What js/host.js would have made of the last commit.</summary>
    public string Html { get; private set; } = "";

    public void Commit(byte[] operations)
    {
        Commits.Add(Encoding.UTF8.GetString(operations));
        Html = HtmlReader.Read(operations);
    }

    public void ScheduleFlush() => Scheduled++;
    public void ReportError(Exception error) => Errors.Add(error);

    /// <summary>Decodes a commit buffer. The format is in DomBuffer.cs.</summary>
    private sealed class HtmlReader(byte[] bytes)
    {
        private sealed class DomNode { public string Tag = "", Attributes = "", Content = ""; }

        private readonly Dictionary<int, DomNode> _nodes = new() { [DomBuffer.Container] = new() };
        private int _position;

        public static string Read(byte[] operations)
        {
            var reader = new HtmlReader(operations);
            while (reader._position < operations.Length) reader.ReadOperation();
            return reader._nodes[DomBuffer.Container].Content;
        }

        private void ReadOperation()
        {
            var operation = bytes[_position++];
            var id = Int();
            switch (operation)
            {
                case 1: _nodes[id] = new() { Tag = String() }; break;
                case 2: _nodes[id] = new() { Content = String() }; break;
                case 3: _nodes[id].Attributes += $" {String()}=\"{String()}\""; break;
                case 4: String(); Int(); break;
                case 5: _nodes[id].Content += ToHtml(_nodes[Int()]); break;
                default: throw new InvalidDataException($"Unknown operation {operation}.");
            }
        }

        private static string ToHtml(DomNode node) =>
            node.Tag == "" ? node.Content : $"<{node.Tag}{node.Attributes}>{node.Content}</{node.Tag}>";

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
}
