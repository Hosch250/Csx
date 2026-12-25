namespace Fibra;

/// <summary>The router's hooks. They need a Router around the component.</summary>
public static class Routing
{
    /// <summary>The current address. The component renders again when it changes.</summary>
    public static Address UseAddress() => AddressContext.Use();

    /// <summary>For going somewhere without a link, such as after saving a form.</summary>
    public static Navigation UseNavigation() => NavigationContext.Use();

    internal static InvalidOperationException NoRouter() =>
        new("Link, UseAddress and UseNavigation only work inside a <Router>. Put one around the app.");
}

internal sealed partial class AddressContext : Context<Address>
{
    public static Address Default => throw Routing.NoRouter();
}

internal sealed partial class NavigationContext : Context<Navigation>
{
    public static Navigation Default => throw Routing.NoRouter();
}
