using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using Fibra.Browser;

namespace Fibra;

/// <summary>The entry point. wwwroot/host.js must have connected the runtime before Main runs.</summary>
[SupportedOSPlatform("browser")]
public static partial class Dom
{
    private static readonly List<Root> Roots = [];

    /// <summary>Creates a root in the element that matches a CSS selector. It replaces the element's content.</summary>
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
        public void ScheduleEffects() => JsScheduleEffects(root);
        public void ScheduleTransition() => JsScheduleTransition(root);
        public TimeSpan Now => Stopwatch.GetElapsedTime(0);
        public void RegisterContainer(int id, IJsObject element) => JsRegisterContainer(root, id, JsHandle.ToNative(element));
        public IJsObject GetNode(int id) => new JsHandle(() => JsGetNode(root, id));
        public int GetId(IJsObject element) => JsGetId(root, JsHandle.ToNative(element));
        public void ReportError(Exception error) => Console.Error.WriteLine($"Fibra: unhandled exception. {error}");
        public void Warn(string message) => Console.Error.WriteLine($"Fibra warning: {message}");
    }

    [JSImport("createRoot", "fibra-dom")]
    private static partial void JsCreateRoot(int root, string selector);

    [JSImport("commit", "fibra-dom")]
    private static partial void JsCommit(int root, [JSMarshalAs<JSType.MemoryView>] Span<byte> operations);

    [JSImport("scheduleFlush", "fibra-dom")]
    private static partial void JsScheduleFlush(int root);

    [JSImport("scheduleEffects", "fibra-dom")]
    private static partial void JsScheduleEffects(int root);

    [JSImport("scheduleTransition", "fibra-dom")]
    private static partial void JsScheduleTransition(int root);

    [JSImport("registerContainer", "fibra-dom")]
    private static partial void JsRegisterContainer(int root, int id, JSObject element);

    [JSImport("getNode", "fibra-dom")]
    private static partial JSObject JsGetNode(int root, int id);

    [JSImport("getId", "fibra-dom")]
    private static partial int JsGetId(int root, JSObject element);

    [JSImport("loadAssembly", "fibra-dom")]
    private static partial Task JsLoadAssembly(string name);

    /// <summary>Runs before Main.</summary>
    [JSExport]
    internal static void Start(string language, string environment)
    {
        DevelopmentWarnings.IsDevelopment = environment == "Development";
        Js.Runtime = new JsRuntime();
        LazyAssembly.Loader = JsLoadAssembly;
        try { Culture.Set(language); }
        catch (CultureNotFoundException) { /* The app has no data for it, so .NET's own choice stays. */ }
    }

    [JSExport]
    internal static void Dispatch(int root, int node, string type, JSObject browserEvent) =>
        Roots[root].Dispatch(node, type, new JsHandle(browserEvent));

    [JSExport]
    internal static void DispatchEnterLeave(int root, string kind, int from, int to, JSObject browserEvent) =>
        Roots[root].DispatchEnterLeave(kind, from, to, new JsHandle(browserEvent));

    [JSExport]
    internal static void Flush(int root) => Roots[root].Flush();

    [JSExport]
    internal static void ContinueTransition(int root) => Roots[root].ContinueTransition();
}
