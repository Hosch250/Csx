namespace Fibra.Browser;

/// <summary>Reports size changes of elements. Dispose it to stop.</summary>
public sealed class ResizeObserver(Action<IReadOnlyList<ResizeObserverEntry>> callback) : IDisposable
{
    private readonly IJsObject _handle =
        Js.Runtime.CreateObserver("ResizeObserver", entries => callback(Js.List<ResizeObserverEntry>(entries)), 0);

    public void Observe(DomElement target) => _handle.Call("observe", target);
    public void Unobserve(DomElement target) => _handle.Call("unobserve", target);
    public void Dispose() => _handle.Call("disconnect");
}

/// <summary>Reports when elements scroll into or out of view. Dispose it to stop.</summary>
/// <param name="threshold">How much of the element must be visible, from 0 to 1.</param>
public sealed class IntersectionObserver(Action<IReadOnlyList<IntersectionObserverEntry>> callback, double threshold = 0) : IDisposable
{
    private readonly IJsObject _handle = Js.Runtime.CreateObserver(
        "IntersectionObserver", entries => callback(Js.List<IntersectionObserverEntry>(entries)), threshold);

    public void Observe(DomElement target) => _handle.Call("observe", target);
    public void Unobserve(DomElement target) => _handle.Call("unobserve", target);
    public void Dispose() => _handle.Call("disconnect");
}
