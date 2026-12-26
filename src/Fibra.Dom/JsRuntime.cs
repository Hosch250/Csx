using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using Fibra.Browser;

namespace Fibra;

/// <summary>A JavaScript object that Fibra.Browser's bindings can use.</summary>
[SupportedOSPlatform("browser")]
internal sealed partial class JsHandle : IJsObject
{
    private readonly Func<JSObject>? _find;
    private JSObject? _native;

    public JsHandle(JSObject native) => _native = native;

    /// <summary>One that is only looked up when it's used, because most refs and event targets never are.</summary>
    public JsHandle(Func<JSObject> find) => _find = find;

    /// <summary>.NET can only pass null. browser.js puts "undefined" in the place of this object.</summary>
    private static readonly Lazy<JSObject> UndefinedMarker = new(JsGetUndefinedMarker);

    private JSObject Native => _native ??= _find!();

    public object? Get(string property) => FromNative(JsGet(Native, property));
    public void Set(string property, object? value) => JsSet(Native, property, ToNativeValue(value));
    public async Task<object?> GetAsync(string property) => FromNative(await JsGetAsync(Native, property));
    public object? Call(string method, params object?[] arguments) => FromNative(JsCall(Native, method, ToNative(arguments)));
    public async Task<object?> CallAsync(string method, params object?[] arguments) =>
        FromNative(await JsCallAsync(Native, method, ToNative(arguments)));

    public static JSObject ToNative(IJsObject value) => ((JsHandle)value).Native;

    private static object? FromNative(object? value) => value is JSObject native ? new JsHandle(native) : value;
    private static object? ToNativeValue(object? value) => value is JsHandle handle ? handle.Native : value == Js.Undefined ? UndefinedMarker.Value : value;
    internal static object?[] ToNative(object?[] arguments) => Js.TrimArguments(arguments).Select(ToNativeValue).ToArray();

    // .NET has one proxy per JavaScript object.
    public override bool Equals(object? obj) => obj is JsHandle other && ReferenceEquals(Native, other.Native);
    public override int GetHashCode() => Native.GetHashCode();

    [JSImport("getUndefinedMarker", "fibra-browser")]
    private static partial JSObject JsGetUndefinedMarker();

    [JSImport("get", "fibra-browser")]
    [return: JSMarshalAs<JSType.Any>]
    private static partial object? JsGet(JSObject target, string property);

    [JSImport("getAsync", "fibra-browser")]
    [return: JSMarshalAs<JSType.Promise<JSType.Any>>]
    private static partial Task<object?> JsGetAsync(JSObject target, string property);

    [JSImport("set", "fibra-browser")]
    private static partial void JsSet(JSObject target, string property, [JSMarshalAs<JSType.Any>] object? value);

    [JSImport("call", "fibra-browser")]
    [return: JSMarshalAs<JSType.Any>]
    private static partial object? JsCall(JSObject target, string method, [JSMarshalAs<JSType.Array<JSType.Any>>] object?[] arguments);

    [JSImport("callAsync", "fibra-browser")]
    [return: JSMarshalAs<JSType.Promise<JSType.Any>>]
    private static partial Task<object?> JsCallAsync(JSObject target, string method, [JSMarshalAs<JSType.Array<JSType.Any>>] object?[] arguments);
}

/// <summary>Runs Fibra.Browser through JavaScript interop. The other side is wwwroot/browser.js.</summary>
[SupportedOSPlatform("browser")]
internal sealed partial class JsRuntime : IJsRuntime
{
    public IJsObject Global(string name) => new JsHandle(JsGlobal(name));

    public Action Listen(IJsObject target, string eventType, Action<IJsObject> listener, ListenOptions options)
    {
        var id = JsListen(JsHandle.ToNative(target), eventType, e => listener(new JsHandle(e)), options.Capture, options.Once, options.Passive);
        return () => JsUnlisten(id);
    }

    public Action Schedule(string function, Action callback, double milliseconds)
    {
        var id = JsSchedule(function, callback, milliseconds);
        return () => JsCancel(function, id);
    }

    public Action RequestFrame(Action<double> callback)
    {
        var id = JsRequestFrame(callback);
        return () => JsCancel("requestAnimationFrame", id);
    }

    public IJsObject New(string type, params object?[] arguments) => new JsHandle(JsNew(type, JsHandle.ToNative(arguments)));

    public IJsObject CreateObserver(string type, Action<IJsObject> callback, double threshold) =>
        new JsHandle(JsCreateObserver(type, entries => callback(new JsHandle(entries)), threshold));

    public IJsObject CreateFormData(IJsObject form, IJsObject? submitter) =>
        new JsHandle(JsCreateFormData(JsHandle.ToNative(form), submitter is null ? null : JsHandle.ToNative(submitter)));

    public async Task<byte[]> ReadBytesAsync(IJsObject blob)
    {
        // A promise can't have a byte array as its result, but an object with one.
        using var result = await JsReadBytes(JsHandle.ToNative(blob));
        return result.GetPropertyAsByteArray("bytes")!;
    }

    [JSImport("global", "fibra-browser")]
    private static partial JSObject JsGlobal(string name);

    [JSImport("listen", "fibra-browser")]
    private static partial int JsListen(JSObject target, string type, [JSMarshalAs<JSType.Function<JSType.Object>>] Action<JSObject> listener,
        bool capture, bool once, bool? passive);

    [JSImport("unlisten", "fibra-browser")]
    private static partial void JsUnlisten(int id);

    [JSImport("schedule", "fibra-browser")]
    private static partial double JsSchedule(string function, [JSMarshalAs<JSType.Function>] Action callback, double milliseconds);

    [JSImport("requestFrame", "fibra-browser")]
    private static partial double JsRequestFrame([JSMarshalAs<JSType.Function<JSType.Number>>] Action<double> callback);

    [JSImport("create", "fibra-browser")]
    private static partial JSObject JsNew(string type, [JSMarshalAs<JSType.Array<JSType.Any>>] object?[] arguments);

    [JSImport("cancel", "fibra-browser")]
    private static partial void JsCancel(string function, double id);

    [JSImport("createObserver", "fibra-browser")]
    private static partial JSObject JsCreateObserver(string type, [JSMarshalAs<JSType.Function<JSType.Object>>] Action<JSObject> callback, double threshold);

    [JSImport("createFormData", "fibra-browser")]
    private static partial JSObject JsCreateFormData(JSObject form, JSObject? submitter);

    [JSImport("readBytes", "fibra-browser")]
    private static partial Task<JSObject> JsReadBytes(JSObject blob);
}
