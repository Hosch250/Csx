using Fibra.Browser;

namespace Fibra;

// The event types follow React's. Each reads its values from the browser's event once, when it is created.

/// <summary>A change to a form control. For text it comes with every keystroke, as in React.</summary>
public sealed class ChangeEvent<TTarget> : Event, IEvent<ChangeEvent<TTarget>> where TTarget : DomElement, IJsWrapper<TTarget>
{
    private readonly TTarget? _target;

    /// <summary>An event without a browser, for tests.</summary>
    public ChangeEvent(TTarget target) => _target = target;
    private ChangeEvent(IJsObject native) : base(native) { }
    static ChangeEvent<TTarget> IEvent<ChangeEvent<TTarget>>.Read(IJsObject native) => new(native);

    /// <summary>The control, such as an HtmlInputElement with its Value and Checked.</summary>
    public new TTarget Target => _target ?? base.Target!.As<TTarget>();
}

public class UIEvent : Event, IEvent<UIEvent>
{
    public UIEvent() { }
    private protected UIEvent(IJsObject native) : base(native) => Detail = (int)Js.Number(native.Get("detail"));
    static UIEvent IEvent<UIEvent>.Read(IJsObject native) => new(native);

    /// <summary>For clicks, how many in a row.</summary>
    public int Detail { get; init; }
}

/// <summary>An event that knows which modifier keys were down.</summary>
public abstract class ModifiedEvent : UIEvent
{
    private protected ModifiedEvent() { }

    private protected ModifiedEvent(IJsObject native) : base(native)
    {
        AltKey = Js.Bool(native.Get("altKey"));
        CtrlKey = Js.Bool(native.Get("ctrlKey"));
        MetaKey = Js.Bool(native.Get("metaKey"));
        ShiftKey = Js.Bool(native.Get("shiftKey"));
    }

    public bool AltKey { get; init; }
    public bool CtrlKey { get; init; }
    public bool MetaKey { get; init; }
    public bool ShiftKey { get; init; }
}

public class MouseEvent : ModifiedEvent, IEvent<MouseEvent>
{
    public MouseEvent() { }

    private protected MouseEvent(IJsObject native) : base(native)
    {
        ClientX = Js.Number(native.Get("clientX"));
        ClientY = Js.Number(native.Get("clientY"));
        PageX = Js.Number(native.Get("pageX"));
        PageY = Js.Number(native.Get("pageY"));
        ScreenX = Js.Number(native.Get("screenX"));
        ScreenY = Js.Number(native.Get("screenY"));
        Button = (int)Js.Number(native.Get("button"));
        Buttons = (int)Js.Number(native.Get("buttons"));
        RelatedTarget = Js.NullableWrap<DomElement>(native.Get("relatedTarget"));
    }

    static MouseEvent IEvent<MouseEvent>.Read(IJsObject native) => new(native);

    public double ClientX { get; init; }
    public double ClientY { get; init; }
    public double PageX { get; init; }
    public double PageY { get; init; }
    public double ScreenX { get; init; }
    public double ScreenY { get; init; }
    /// <summary>0 is the main button, 1 the middle one, 2 the secondary one.</summary>
    public int Button { get; init; }
    /// <summary>The buttons that are down: 1 for the main one, plus 2 for the secondary one, plus 4 for the middle one.</summary>
    public int Buttons { get; init; }
    public DomElement? RelatedTarget { get; init; }
}

public sealed class DragEvent : MouseEvent, IEvent<DragEvent>
{
    public DragEvent() { }
    private DragEvent(IJsObject native) : base(native) => DataTransfer = Js.NullableWrap<DataTransfer>(native.Get("dataTransfer"));
    static DragEvent IEvent<DragEvent>.Read(IJsObject native) => new(native);

    public DataTransfer? DataTransfer { get; init; }
}

public sealed class PointerEvent : MouseEvent, IEvent<PointerEvent>
{
    public PointerEvent() { }

    private PointerEvent(IJsObject native) : base(native)
    {
        PointerId = (int)Js.Number(native.Get("pointerId"));
        PointerType = Js.String(native.Get("pointerType"));
        IsPrimary = Js.Bool(native.Get("isPrimary"));
        Pressure = Js.Number(native.Get("pressure"));
    }

    static PointerEvent IEvent<PointerEvent>.Read(IJsObject native) => new(native);

    public int PointerId { get; init; }
    /// <summary>"mouse", "pen" or "touch".</summary>
    public string PointerType { get; init; } = "";
    public bool IsPrimary { get; init; }
    public double Pressure { get; init; }
}

public sealed class WheelEvent : MouseEvent, IEvent<WheelEvent>
{
    public WheelEvent() { }

    private WheelEvent(IJsObject native) : base(native)
    {
        DeltaX = Js.Number(native.Get("deltaX"));
        DeltaY = Js.Number(native.Get("deltaY"));
        DeltaMode = (int)Js.Number(native.Get("deltaMode"));
    }

    static WheelEvent IEvent<WheelEvent>.Read(IJsObject native) => new(native);

    public double DeltaX { get; init; }
    public double DeltaY { get; init; }
    /// <summary>The unit of the deltas: 0 for pixels, 1 for lines, 2 for pages.</summary>
    public int DeltaMode { get; init; }
}

public sealed class KeyboardEvent : ModifiedEvent, IEvent<KeyboardEvent>
{
    public KeyboardEvent() { }

    private KeyboardEvent(IJsObject native) : base(native)
    {
        Key = Js.String(native.Get("key"));
        Code = Js.String(native.Get("code"));
        Repeat = Js.Bool(native.Get("repeat"));
        IsComposing = Js.Bool(native.Get("isComposing"));
    }

    static KeyboardEvent IEvent<KeyboardEvent>.Read(IJsObject native) => new(native);

    /// <summary>The key's meaning, such as "a" or "Enter".</summary>
    public string Key { get; init; } = "";
    /// <summary>The physical key, such as "KeyA".</summary>
    public string Code { get; init; } = "";
    public bool Repeat { get; init; }
    /// <summary>Whether an input method is composing a character, so that Enter doesn't mean "done" yet.</summary>
    public bool IsComposing { get; init; }
}

public sealed class TouchEvent : ModifiedEvent, IEvent<TouchEvent>
{
    public TouchEvent() { }

    private TouchEvent(IJsObject native) : base(native)
    {
        Touches = Js.List<Touch>(native.Get("touches"));
        ChangedTouches = Js.List<Touch>(native.Get("changedTouches"));
    }

    static TouchEvent IEvent<TouchEvent>.Read(IJsObject native) => new(native);

    public IReadOnlyList<Touch> Touches { get; init; } = [];
    public IReadOnlyList<Touch> ChangedTouches { get; init; } = [];
}

/// <summary>One finger of a <see cref="TouchEvent"/>.</summary>
public sealed record Touch(int Identifier, double ClientX, double ClientY) : IJsWrapper<Touch>
{
    public static Touch Wrap(IJsObject handle) => new(
        (int)Js.Number(handle.Get("identifier")), Js.Number(handle.Get("clientX")), Js.Number(handle.Get("clientY")));
}

public sealed class FocusEvent : UIEvent, IEvent<FocusEvent>
{
    public FocusEvent() { }
    private FocusEvent(IJsObject native) : base(native) => RelatedTarget = Js.NullableWrap<DomElement>(native.Get("relatedTarget"));
    static FocusEvent IEvent<FocusEvent>.Read(IJsObject native) => new(native);

    /// <summary>The element that loses the focus in onFocus, or gets it in onBlur.</summary>
    public DomElement? RelatedTarget { get; init; }
}

public sealed class InputEvent : UIEvent, IEvent<InputEvent>
{
    public InputEvent() { }
    private InputEvent(IJsObject native) : base(native) => Data = Js.NullableString(native.Get("data"));
    static InputEvent IEvent<InputEvent>.Read(IJsObject native) => new(native);

    /// <summary>The inserted text.</summary>
    public string? Data { get; init; }
}

public sealed class CompositionEvent : UIEvent, IEvent<CompositionEvent>
{
    public CompositionEvent() { }
    private CompositionEvent(IJsObject native) : base(native) => Data = Js.String(native.Get("data"));
    static CompositionEvent IEvent<CompositionEvent>.Read(IJsObject native) => new(native);

    public string Data { get; init; } = "";
}

public sealed class SubmitEvent : Event, IEvent<SubmitEvent>
{
    public SubmitEvent() { }
    private SubmitEvent(IJsObject native) : base(native) => Submitter = Js.NullableWrap<HtmlElement>(native.Get("submitter"));
    static SubmitEvent IEvent<SubmitEvent>.Read(IJsObject native) => new(native);

    /// <summary>The button that submitted the form.</summary>
    public HtmlElement? Submitter { get; init; }
}

public sealed class ClipboardEvent : Event, IEvent<ClipboardEvent>
{
    public ClipboardEvent() { }
    private ClipboardEvent(IJsObject native) : base(native) => ClipboardData = Js.NullableWrap<DataTransfer>(native.Get("clipboardData"));
    static ClipboardEvent IEvent<ClipboardEvent>.Read(IJsObject native) => new(native);

    public DataTransfer? ClipboardData { get; init; }
}

public sealed class AnimationEvent : Event, IEvent<AnimationEvent>
{
    public AnimationEvent() { }
    private AnimationEvent(IJsObject native) : base(native) => AnimationName = Js.String(native.Get("animationName"));
    static AnimationEvent IEvent<AnimationEvent>.Read(IJsObject native) => new(native);

    public string AnimationName { get; init; } = "";
}

public sealed class TransitionEvent : Event, IEvent<TransitionEvent>
{
    public TransitionEvent() { }
    private TransitionEvent(IJsObject native) : base(native) => PropertyName = Js.String(native.Get("propertyName"));
    static TransitionEvent IEvent<TransitionEvent>.Read(IJsObject native) => new(native);

    public string PropertyName { get; init; } = "";
}

/// <summary>A details element, dialog or popover that opens or closes.</summary>
public sealed class ToggleEvent : Event, IEvent<ToggleEvent>
{
    public ToggleEvent() { }

    private ToggleEvent(IJsObject native) : base(native)
    {
        OldState = Js.String(native.Get("oldState"));
        NewState = Js.String(native.Get("newState"));
    }

    static ToggleEvent IEvent<ToggleEvent>.Read(IJsObject native) => new(native);

    public string OldState { get; init; } = "";
    /// <summary>"open" or "closed".</summary>
    public string NewState { get; init; } = "";
}
