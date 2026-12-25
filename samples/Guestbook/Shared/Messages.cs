using System.Text.Json.Serialization;

namespace GuestbookShared;

/// <summary>What the form sends.</summary>
public sealed record NewMessage(string Name, string Text);

public sealed record Message(int Id, string Name, string Text, DateTimeOffset SentAt);

/// <summary>The server's answer to a message that it doesn't accept.</summary>
public sealed record Rejection(string Reason);

/// <summary>Reads and writes the JSON without reflection, which a published app doesn't have.</summary>
[JsonSourceGenerationOptions(System.Text.Json.JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(NewMessage)), JsonSerializable(typeof(Message[])), JsonSerializable(typeof(Rejection))]
public sealed partial class GuestbookJson : JsonSerializerContext;
