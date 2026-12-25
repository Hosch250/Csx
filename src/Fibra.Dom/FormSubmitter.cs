using Fibra.Browser;

namespace Fibra;

/// <summary>Runs the function in a form's action, or in the formAction of the button that submitted it.</summary>
internal sealed class FormSubmitter(Root root)
{
    /// <summary>After the handlers of the submit event, which can prevent it.</summary>
    /// <param name="button">The one that submitted the form, if it's in the tree.</param>
    public void Submit(Fiber form, Fiber? button, IJsObject native)
    {
        if (native.Get("defaultPrevented") is true || ActionOf(form, button) is not { } action) return;
        native.Call("preventDefault");
        Run(form, action, FormData.Of(root.GetNode(form.NodeId), native.Get("submitter") as IJsObject));
    }

    /// <summary>Null when the browser has to submit the form itself, to a URL.</summary>
    private static SubmitAction? ActionOf(Fiber form, Fiber? button)
    {
        if (button?.CommittedProps is { } props && (props.SubmitAction is not null || props.Attributes.GetValueOrDefault("formaction") is not null))
            return props.SubmitAction;
        return form.CommittedProps?.SubmitAction;
    }

    private async void Run(Fiber form, SubmitAction action, FormData data)
    {
        try
        {
            if (action.IsAsync) await RunAsync(form.Form ??= new(), action, data);
            else _ = action.Invoke(data);
        }
        catch (Exception error)
        {
            root.CaptureError(form, error);
            return;
        }
        root.ResetForm(form, afterTransition: action.IsAsync);
    }

    /// <summary>As a transition, so that UseOptimistic works in it, and so that its state arrives together with the reset.</summary>
    private static async Task RunAsync(FormState state, SubmitAction action, FormData data)
    {
        var task = TransitionScope.RunAsync(() => action.Invoke(data)!);
        if (task.IsCompleted)
        {
            await task;
            return;
        }
        state.Begin(data);
        try { await task; }
        finally { state.End(); }
    }
}
