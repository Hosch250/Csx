using System.Globalization;

namespace Fibra;

/// <summary>The culture that numbers in text children are formatted with (spec 5.8).</summary>
public static class Culture
{
    /// <summary>Null until it's set. Kept here because CultureInfo.CurrentCulture is undone when an async method returns.</summary>
    public static CultureInfo? Current { get; private set; }

    /// <summary>Raised by <see cref="Set(string)"/>. The renderer then renders everything again.</summary>
    public static event Action? Changed;

    /// <summary>Changes the culture, by a name such as "de-DE", and re-renders.</summary>
    public static void Set(string name) => Set(CultureInfo.GetCultureInfo(name));

    public static void Set(CultureInfo culture)
    {
        Current = culture;
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.DefaultThreadCurrentUICulture = culture;
        Apply();
        Changed?.Invoke();
    }

    /// <summary>For tests.</summary>
    internal static void Reset() =>
        Current = CultureInfo.DefaultThreadCurrentCulture = CultureInfo.DefaultThreadCurrentUICulture = null;

    /// <summary>Makes the culture current on this thread. The renderer calls it before it runs the app's code.</summary>
    public static void Apply()
    {
        if (Current is { } culture) CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = culture;
    }
}
