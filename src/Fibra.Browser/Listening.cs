namespace Fibra.Browser
{
    /// <summary>How to listen for an event. Each has the browser's default when it isn't set.</summary>
    public sealed record ListenOptions
    {
        internal static readonly ListenOptions None = new();

        /// <summary>Whether to get the event on its way down, before the elements inside do.</summary>
        public bool Capture { get; init; }
        /// <summary>Whether to stop listening after the first event.</summary>
        public bool Once { get; init; }
        /// <summary>
        /// True promises not to call PreventDefault, so that scrolling needn't wait. The browser assumes that for "wheel"
        /// and touch events on the window and the document: pass false there to prevent scrolling.
        /// </summary>
        public bool? Passive { get; init; }
    }
}

namespace Fibra
{
    /// <summary>Lets an event type create itself from the browser's event. MouseEvent and the others in Fibra.Html implement it.</summary>
    public interface IEvent<TSelf> where TSelf : IEvent<TSelf>
    {
        static abstract TSelf Read(Browser.IJsObject native);
    }
}
