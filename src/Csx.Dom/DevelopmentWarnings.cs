using System.Diagnostics.CodeAnalysis;

namespace Csx;

/// <summary>Whether to warn about mistakes in the app's code that users can't do anything about.</summary>
internal static class DevelopmentWarnings
{
    /// <summary>Whether the app has the code. Csx.Sdk.targets turns it off for Release builds, and publishing then removes it.</summary>
    [FeatureSwitchDefinition("Csx.DevelopmentWarnings")]
    private static bool IsSupported { get; } = !AppContext.TryGetSwitch("Csx.DevelopmentWarnings", out var isSupported) || isSupported;

    /// <summary>Whether .NET's application environment is "Development". Tests have none, and get the warnings.</summary>
    public static bool IsDevelopment { get; set; } = true;

    public static bool AreOn => IsSupported && IsDevelopment;
}
