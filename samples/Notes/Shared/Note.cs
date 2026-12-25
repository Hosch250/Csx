using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace NotesShared;

public sealed record Note(Guid Id, string Text)
{
    /// <summary>The server refuses longer ones. The app doesn't check, so that you can see it take a note back.</summary>
    public const int MaxLength = 40;
}

/// <summary>Reads and writes the JSON without reflection, which a published app doesn't have.</summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(ImmutableList<Note>))]
public sealed partial class NotesJson : JsonSerializerContext;
