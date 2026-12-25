namespace Fibra.Browser;

/// <summary>Binary data, such as a <see cref="File"/>. The rest is generated.</summary>
public partial class Blob
{
    /// <summary>
    /// Reads all of it into memory, so check Size first. Read a large one in pieces: Slice(start, end).Bytes().
    /// Throws when the file was changed or deleted since it was chosen.
    /// </summary>
    public Task<byte[]> Bytes() => Js.Runtime.ReadBytesAsync(Handle);
}
