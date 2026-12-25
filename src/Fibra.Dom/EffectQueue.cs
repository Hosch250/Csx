namespace Fibra;

/// <summary>The effects that run after the browser has painted.</summary>
internal sealed class EffectQueue(Root root)
{
    private List<(Fiber Fiber, EffectCell Effect)> _effects = [];
    private List<(Fiber Fiber, EffectCell Effect)> _cleanups = [];

    public bool IsEmpty => _effects.Count == 0 && _cleanups.Count == 0;

    public void Add(Fiber fiber, EffectCell effect) => _effects.Add((fiber, effect));

    /// <summary>For a component that was removed.</summary>
    public void AddCleanup(Fiber fiber, EffectCell effect) => _cleanups.Add((fiber, effect));

    /// <summary>Runs all cleanups before any effect, as React does.</summary>
    public void Flush()
    {
        var (effects, cleanups) = (_effects, _cleanups);
        (_effects, _cleanups) = ([], []);
        foreach (var (fiber, effect) in cleanups.Concat(effects)) Guard(fiber, effect.CleanUp);
        foreach (var (fiber, effect) in effects)
            if (!fiber.IsRemoved) Guard(fiber, effect.Run);
    }

    /// <summary>Runs app code whose exceptions belong to the nearest ErrorBoundary.</summary>
    public void Guard(Fiber fiber, Action action)
    {
        try { action(); }
        catch (Exception error) { root.CaptureError(fiber, error); }
    }
}
