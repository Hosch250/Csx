using Fibra.Browser;

namespace Fibra;

/// <summary>What a root needs from the page.</summary>
internal interface IDomHost
{
    /// <summary>Applies the operations of a <see cref="DomBuffer"/>.</summary>
    void Commit(byte[] operations);

    /// <summary>Calls <see cref="Root.Flush"/> soon, after the current code finishes.</summary>
    void ScheduleFlush();

    /// <summary>Calls <see cref="Root.Flush"/> after the browser has painted.</summary>
    void ScheduleEffects();

    /// <summary>Calls <see cref="Root.ContinueTransition"/> soon, after the browser had time for events and for painting.</summary>
    void ScheduleTransition();

    /// <summary>The time since some fixed moment.</summary>
    TimeSpan Now { get; }

    /// <summary>Gives an existing element an id, so that a portal can render into it.</summary>
    void RegisterContainer(int id, IJsObject element);

    IJsObject GetNode(int id);
    /// <summary>The id of an element that this root rendered, or 0.</summary>
    int GetId(IJsObject element);
    void ReportError(Exception error);
    void Warn(string message);
}
