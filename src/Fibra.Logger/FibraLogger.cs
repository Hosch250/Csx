using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.Build.Framework;

namespace Fibra.Logger;

/// <summary>
/// The usual console output of a build, with the CSX wording for errors in .csxm files (spec 9.4). It takes the place of
/// MSBuild's own logger, because a second logger can't change what the first one writes.
/// </summary>
public sealed class FibraLogger : INodeLogger
{
    private readonly Wording _wording = new();
    /// <summary>What happened before <see cref="_console"/> was there.</summary>
    private readonly List<BuildEventArgs> _held = [];
    private EventRelay? _events;
    private INodeLogger? _console;
    private int _nodeCount;

    public LoggerVerbosity Verbosity { get; set; }
    public string? Parameters { get; set; }

    public void Initialize(IEventSource eventSource) => Initialize(eventSource, 1);

    public void Initialize(IEventSource eventSource, int nodeCount)
    {
        _nodeCount = nodeCount;
        _events = new(eventSource);
        eventSource.AnyEventRaised += (_, e) => Receive(e);
    }

    public void Shutdown() => _console?.Shutdown();

    private void Receive(BuildEventArgs e)
    {
        if (e is BuildMessageEventArgs message) _wording.Read(message);
        if (_console is null)
        {
            _held.Add(e);
            // By then, there has been a message with the command line. A build that fails early only has an end.
            if (e is ProjectEvaluationStartedEventArgs or ProjectStartedEventArgs or BuildFinishedEventArgs) StartConsole();
        }
        else _events!.Raise(e is BuildErrorEventArgs error ? _wording.Improve(error) : e);
    }

    private void StartConsole()
    {
        var arguments = _held.OfType<BuildMessageEventArgs>().SelectMany(m => ArgumentsIn(m.Message ?? "")).ToArray();
        _console = CreateConsole(arguments);
        _console.Verbosity = Verbosity;
        _console.Parameters = string.Join(";", ConsoleParameters(arguments).Prepend(_console.Parameters).Where(p => !string.IsNullOrEmpty(p)));
        _console.Initialize(_events!, _nodeCount);
        foreach (var held in _held) _events!.Raise(held is BuildErrorEventArgs error ? _wording.Improve(error) : held);
        _held.Clear();
    }

    /// <summary>
    /// The options in a message such as: Command line arguments = "MSBuild.exe -restore". The process has other arguments,
    /// because it can be a server that builds for many commands.
    /// </summary>
    private static IEnumerable<string> ArgumentsIn(string message) =>
        Regex.Matches(message, "(?<=\\s)(--?|/)[a-z][^\\s\"]*", RegexOptions.IgnoreCase).Cast<Match>().Select(m => m.Value);

    /// <summary>What MSBuild tells its own console logger, but not others. "dotnet build" asks for the summary this way.</summary>
    private static IEnumerable<string> ConsoleParameters(IEnumerable<string> arguments) => arguments
        .Select(a => Regex.Match(a, "^(?:--?|/)(?:clp|consoleLoggerParameters|tlp|terminalLoggerParameters):(.+)$", RegexOptions.IgnoreCase))
        .Where(m => m.Success).Select(m => m.Groups[1].Value).Prepend("ShowProjectFile=true");

    /// <summary>
    /// MSBuild chooses, from the arguments and the kind of terminal. Reflection, because a reference to Microsoft.Build
    /// would tie the DLL to one version of it.
    /// </summary>
    private static INodeLogger CreateConsole(string[] arguments)
    {
        var type = Type.GetType("Microsoft.Build.Logging.TerminalLogger, Microsoft.Build", throwOnError: true)!;
        var create = type.GetMethod("CreateTerminalOrConsoleLogger", BindingFlags.Public | BindingFlags.Static, null, [typeof(string[])], null)
            ?? throw new LoggerException("Fibra.Logger needs the MSBuild of the .NET 11 SDK.");
        return (INodeLogger)create.Invoke(null, [arguments])!;
    }
}
