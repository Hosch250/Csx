using Fibra.Browser;

namespace Fibra;

internal static class LinkClicks
{
    /// <summary>False when the browser would open the link somewhere else, or download it.</summary>
    public static bool IsForApp(MouseEvent e) =>
        e is { Button: 0, AltKey: false, CtrlKey: false, MetaKey: false, ShiftKey: false }
        && e.CurrentTarget?.As<HtmlAnchorElement>() is { } link
        && link.Target is "" or "_self" && !link.HasAttribute("download");
}
