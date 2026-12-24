using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;

namespace Csx;

/// <summary>The entry point. wwwroot/host.js must have registered the "csx-dom" module before Main runs.</summary>
[SupportedOSPlatform("browser")]
public static partial class Dom
{
    private static readonly List<Root> Roots = [];

    public static Root CreateRoot(string selector)
    {
        var id = Roots.Count;
        JsCreateRoot(id, selector);
        var root = new Root(new BrowserHost(id));
        Roots.Add(root);
        return root;
    }

    private sealed class BrowserHost(int root) : IDomHost
    {
        public void Commit(byte[] operations) => JsCommit(root, operations);
        public void ScheduleFlush() => JsScheduleFlush(root);
        public void ReportError(Exception error) => Console.Error.WriteLine($"CSX: an event handler threw. {error}");
    }

    [JSImport("createRoot", "csx-dom")]
    private static partial void JsCreateRoot(int root, string selector);

    [JSImport("commit", "csx-dom")]
    private static partial void JsCommit(int root, [JSMarshalAs<JSType.MemoryView>] Span<byte> operations);

    [JSImport("scheduleFlush", "csx-dom")]
    private static partial void JsScheduleFlush(int root);

    [JSExport]
    internal static void Dispatch(int root, int[] handlers, JSObject browserEvent)
    {
        using (browserEvent) Roots[root].Dispatch(handlers, Read(browserEvent));
    }

    private static Event Read(JSObject e)
    {
        Event result = e.GetPropertyAsString("type") is "keydown" or "keyup"
            ? new KeyboardEvent { Key = e.GetPropertyAsString("key") ?? "", Code = e.GetPropertyAsString("code") ?? "" }
            : new MouseEvent
            {
                ClientX = e.GetPropertyAsDouble("clientX"),
                ClientY = e.GetPropertyAsDouble("clientY"),
                Button = e.GetPropertyAsInt32("button"),
            };
        return result with
        {
            AltKey = e.GetPropertyAsBoolean("altKey"),
            CtrlKey = e.GetPropertyAsBoolean("ctrlKey"),
            MetaKey = e.GetPropertyAsBoolean("metaKey"),
            ShiftKey = e.GetPropertyAsBoolean("shiftKey"),
        };
    }

    [JSExport]
    internal static void Flush(int root) => Roots[root].Flush();
}
