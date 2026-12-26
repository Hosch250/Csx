using Fibra.Browser;

namespace Fibra;

/// <summary>Where a form goes: a URL, or a function to call instead (spec 5.3.1).</summary>
public readonly union FormAction(string?, Action?, Action<FormData>?, Func<Task>?, Func<FormData, Task>?);

/// <summary>Lets overload resolution pick a lambda's shape, like <see cref="HandlerOverloads{E}"/>.</summary>
public sealed class FormActionOverloads
{
    internal static readonly FormActionOverloads Instance = new();

    private FormActionOverloads() { }

    public FormAction? Of(string? url) => url;
    public FormAction? Of(Action? action) => action;
    public FormAction? Of(Action<FormData>? action) => action;
    public FormAction? Of(Func<Task>? action) => action;
    public FormAction? Of(Func<FormData, Task>? action) => action;
    public FormAction? Of(FormAction? action) => action;
}

/// <summary>A function to call when a form is submitted. Only an async one returns a task.</summary>
internal sealed record SubmitAction(Func<FormData, Task?> Invoke, bool IsAsync)
{
    /// <summary>Null for a URL, and when there's none.</summary>
    public static SubmitAction? Create(FormAction? action) => action?.Value switch
    {
        Action run => new(_ => { run(); return null; }, IsAsync: false),
        Action<FormData> run => new(data => { run(data); return null; }, IsAsync: false),
        Func<Task> run => new(_ => run(), IsAsync: true),
        Func<FormData, Task> run => new(data => run(data), IsAsync: true),
        _ => null,
    };
}

public static partial class Html
{
    // What the attributes lower to: action={x} becomes action = Html.action.Of(x).
    public static FormActionOverloads action => FormActionOverloads.Instance;
    public static FormActionOverloads formAction => FormActionOverloads.Instance;

    public abstract partial class ElementProps
    {
        /// <summary>The function in "action" or "formAction". The attribute is then set to nothing.</summary>
        internal SubmitAction? SubmitAction { get; private set; }

        private protected void Submit(string name, FormAction? action)
        {
            if (action?.Value is null) return;
            SubmitAction = SubmitAction.Create(action);
            _attributes[name] = action?.Value as string;
        }
    }

    public sealed partial class FormProps
    {
        /// <summary>
        /// A URL, or a function that gets the form's fields, such as async data => …. The form is reset when the function
        /// is done. An exception goes to the nearest ErrorBoundary.
        /// </summary>
        public FormAction? action { init => Submit("action", value); }
    }

    public sealed partial class ButtonProps
    {
        /// <summary>Replaces the form's action when this button submits it.</summary>
        public FormAction? formAction { init => Submit("formaction", value); }
    }

    public sealed partial class InputProps
    {
        /// <inheritdoc cref="ButtonProps.formAction"/>
        public FormAction? formAction { init => Submit("formaction", value); }
    }
}
