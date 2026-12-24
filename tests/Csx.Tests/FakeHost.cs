using System.Text;

namespace Csx.Tests;

/// <summary>Records what a root does, so the renderer can be tested without a browser.</summary>
internal sealed class FakeHost : IDomHost
{
    /// <summary>Each commit's buffer, decoded as text.</summary>
    public List<string> Commits { get; } = [];
    public List<Exception> Errors { get; } = [];
    public int Scheduled { get; private set; }

    public void Commit(byte[] operations) => Commits.Add(Encoding.UTF8.GetString(operations));
    public void ScheduleFlush() => Scheduled++;
    public void ReportError(Exception error) => Errors.Add(error);
}
