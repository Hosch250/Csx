using Fibra.Browser;

namespace Fibra;

/// <summary>What a form is doing.</summary>
/// <param name="IsPending">Whether its async action is running.</param>
/// <param name="Data">The fields that the running action got, or null.</param>
public sealed record FormStatus(bool IsPending, FormData? Data)
{
    internal static readonly FormStatus Idle = new(false, null);
}

/// <summary>Tells the components in a form about its action. The renderer keeps one for each form.</summary>
internal sealed class FormState
{
    private readonly HashSet<Setter<FormStatus>> _listeners = [];
    private int _running;

    public FormStatus Status { get; private set; } = FormStatus.Idle;

    public void Begin(FormData data)
    {
        _running++;
        Status = new(true, data);
        // At once, also when the submit happens in a transition.
        TransitionScope.Run(false, Notify);
    }

    /// <summary>As a part of the action's transition, so it reaches the page together with the result.</summary>
    public void End()
    {
        if (--_running > 0) return;
        Status = FormStatus.Idle;
        TransitionScope.Run(true, Notify);
    }

    public Action Listen(Setter<FormStatus> listener)
    {
        _listeners.Add(listener);
        listener(Status); // It may have changed since the render.
        return () => _listeners.Remove(listener);
    }

    private void Notify()
    {
        foreach (var listener in _listeners.ToArray()) listener(Status);
    }
}

/// <summary>Hooks that need a form.</summary>
public static class FormHooks
{
    /// <summary>
    /// Whether the form around this component is being submitted, for example for a button that all forms use. The form
    /// must be above the component that calls this, not in what it returns.
    /// </summary>
    public static FormStatus UseFormStatus()
    {
        var form = Context.Read<FormState?>(typeof(FormState), () => null);
        var (status, setStatus) = State.UseState(form?.Status ?? FormStatus.Idle);
        State.UseLayoutEffect(() => form?.Listen(setStatus), [form]);
        return status;
    }
}
