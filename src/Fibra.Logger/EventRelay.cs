using Microsoft.Build.Framework;

namespace Fibra.Logger;

/// <summary>The events of a build for another logger, which can get them later than they happened, or changed.</summary>
internal sealed class EventRelay(IEventSource events) : IEventSource4
{
    public event BuildMessageEventHandler? MessageRaised;
    public event BuildErrorEventHandler? ErrorRaised;
    public event BuildWarningEventHandler? WarningRaised;
    public event BuildStartedEventHandler? BuildStarted;
    public event BuildFinishedEventHandler? BuildFinished;
    public event ProjectStartedEventHandler? ProjectStarted;
    public event ProjectFinishedEventHandler? ProjectFinished;
    public event TargetStartedEventHandler? TargetStarted;
    public event TargetFinishedEventHandler? TargetFinished;
    public event TaskStartedEventHandler? TaskStarted;
    public event TaskFinishedEventHandler? TaskFinished;
    public event CustomBuildEventHandler? CustomEventRaised;
    public event BuildStatusEventHandler? StatusEventRaised;
    public event AnyEventHandler? AnyEventRaised;

    public event TelemetryEventHandler? TelemetryLogged
    {
        add { if (events is IEventSource2 source) source.TelemetryLogged += value; }
        remove { if (events is IEventSource2 source) source.TelemetryLogged -= value; }
    }

    /// <summary>To the same handlers, in the same order, as MSBuild does it.</summary>
    public void Raise(BuildEventArgs e)
    {
        switch (e)
        {
            case BuildMessageEventArgs message: MessageRaised?.Invoke(this, message); break;
            case BuildErrorEventArgs error: ErrorRaised?.Invoke(this, error); break;
            case BuildWarningEventArgs warning: WarningRaised?.Invoke(this, warning); break;
            case BuildStartedEventArgs started: BuildStarted?.Invoke(this, started); break;
            case BuildFinishedEventArgs finished: BuildFinished?.Invoke(this, finished); break;
            case ProjectStartedEventArgs started: ProjectStarted?.Invoke(this, started); break;
            case ProjectFinishedEventArgs finished: ProjectFinished?.Invoke(this, finished); break;
            case TargetStartedEventArgs started: TargetStarted?.Invoke(this, started); break;
            case TargetFinishedEventArgs finished: TargetFinished?.Invoke(this, finished); break;
            case TaskStartedEventArgs started: TaskStarted?.Invoke(this, started); break;
            case TaskFinishedEventArgs finished: TaskFinished?.Invoke(this, finished); break;
            case CustomBuildEventArgs custom: CustomEventRaised?.Invoke(this, custom); break;
        }
        if (e is BuildStatusEventArgs status) StatusEventRaised?.Invoke(this, status);
        AnyEventRaised?.Invoke(this, e);
    }

    public void IncludeEvaluationMetaprojects() => (events as IEventSource3)?.IncludeEvaluationMetaprojects();
    public void IncludeEvaluationProfiles() => (events as IEventSource3)?.IncludeEvaluationProfiles();
    public void IncludeTaskInputs() => (events as IEventSource3)?.IncludeTaskInputs();
    public void IncludeEvaluationPropertiesAndItems() => (events as IEventSource4)?.IncludeEvaluationPropertiesAndItems();
}
