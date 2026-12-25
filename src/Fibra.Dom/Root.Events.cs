using Fibra.Browser;

namespace Fibra;

/// <summary>What the browser reports. The handlers of one event run together, and then the root renders once.</summary>
public sealed partial class Root
{
    /// <summary>Handles an event on an element, then renders at most once.</summary>
    internal void Dispatch(int node, string type, IJsObject native)
    {
        if (!_committer.Elements.TryGetValue(node, out var target)) return;
        Batch(() =>
        {
            _events.Dispatch(target, type, native);
            if (type == "submit") _forms.Submit(target, ButtonOf(native), native);
        });
        if (type != "change" || target.IsRemoved) return;
        _committer.RestoreControls(target);
        SendOperations();
    }

    private Fiber? ButtonOf(IJsObject submit) =>
        submit.Get("submitter") is IJsObject button ? _committer.Elements.GetValueOrDefault(_host.GetId(button)) : null;

    /// <param name="from">The element that the pointer left, or 0 when it came from outside.</param>
    internal void DispatchEnterLeave(string kind, int from, int to, IJsObject native) => Batch(() => _events.DispatchEnterLeave(
        kind, _committer.Elements.GetValueOrDefault(from), _committer.Elements.GetValueOrDefault(to), native));

    private void Batch(Action action)
    {
        _transition.Park();
        Culture.Apply();
        var wasBatching = _isBatching;
        _isBatching = true;
        try { action(); }
        finally { _isBatching = wasBatching; }
        if (!_isBatching) Flush();
    }
}
