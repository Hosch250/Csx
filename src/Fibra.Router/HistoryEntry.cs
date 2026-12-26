using System.Globalization;

namespace Fibra;

/// <summary>What the router knows about an entry of the browser's history. The browser keeps it as the entry's state, so it survives a reload.</summary>
/// <param name="Position">How many entries of the app come before it without a gap.</param>
/// <param name="Key">Tells entries apart.</param>
internal sealed record HistoryEntry(int Position, string Key)
{
    public static HistoryEntry First() => new(0, NewKey());

    public HistoryEntry Next() => new(Position + 1, NewKey());

    public string ToState() => string.Create(CultureInfo.InvariantCulture, $"{Position} {Key}");

    /// <summary>Null when the state isn't from a router.</summary>
    public static HistoryEntry? FromState(object? state) =>
        (state as string)?.Split(' ') is [var position, var key] && int.TryParse(position, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            ? new(number, key)
            : null;

    private static string NewKey() => Guid.NewGuid().ToString("N");
}
