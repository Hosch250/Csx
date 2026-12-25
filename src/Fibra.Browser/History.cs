namespace Fibra.Browser;

/// <summary>The pages that this tab has been on. The rest is generated.</summary>
public sealed partial class History
{
    /// <summary>What was stored with the current entry: null, a string, a double, a bool or an <see cref="IJsObject"/>.</summary>
    public object? State => Handle.Get("state");

    /// <summary>Adds an entry with another address, without loading it. The browser doesn't raise "popstate" for this.</summary>
    /// <param name="state">Null, a string, a number or a bool. It's there again when the user comes back to the entry.</param>
    /// <param name="url">On the same site. Without it, the address stays the same.</param>
    public void PushState(object? state, string? url = null) => Handle.Call("pushState", state, "", Js.Optional(url));

    /// <summary>Changes the current entry instead of adding one.</summary>
    /// <inheritdoc cref="PushState"/>
    public void ReplaceState(object? state, string? url = null) => Handle.Call("replaceState", state, "", Js.Optional(url));
}
