using System.Globalization;
using Fibra.Browser;

namespace Fibra;

/// <summary>
/// Where the user had scrolled to on each entry of the browser's history. The browser's own memory doesn't work here: it
/// scrolls before the app has rendered the page.
/// </summary>
internal sealed class ScrollMemory
{
    private const string StorageKey = "fibra.scroll";

    private readonly Dictionary<string, (double X, double Y)> _positions = Load();

    public void Remember(string key) => _positions[key] = (Window.ScrollX, Window.ScrollY);

    /// <summary>False when nothing is known about the entry.</summary>
    public bool Restore(string key)
    {
        if (!_positions.TryGetValue(key, out var position)) return false;
        Window.ScrollTo(position.X, position.Y);
        return true;
    }

    /// <summary>For when the page is loaded again.</summary>
    public void Save()
    {
        var lines = _positions.Select(p => string.Create(CultureInfo.InvariantCulture, $"{p.Key} {p.Value.X} {p.Value.Y}"));
        // The browser throws when the user has turned storage off, or when it's full. Then only reloading forgets.
        try { Window.SessionStorage.SetItem(StorageKey, string.Join('\n', lines)); }
        catch (Exception) { }
    }

    private static Dictionary<string, (double X, double Y)> Load()
    {
        var positions = new Dictionary<string, (double X, double Y)>();
        string? saved = null;
        try { saved = Window.SessionStorage.GetItem(StorageKey); }
        catch (Exception) { }
        foreach (var line in (saved ?? "").Split('\n'))
            if (line.Split(' ') is [var key, var x, var y] && Read(x) is { } left && Read(y) is { } top) positions[key] = (left, top);
        return positions;
    }

    private static double? Read(string number) =>
        double.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : null;
}
