using System.ComponentModel.Composition;
using System.Diagnostics;
using System.IO;
using Microsoft.VisualStudio.LanguageServer.Client;
using Microsoft.VisualStudio.Threading;
using Microsoft.VisualStudio.Utilities;

namespace Fibra.VisualStudio;

/// <summary>
/// Starts the language server when a .csxm file is opened. Visual Studio does the rest: the features are its own, and what
/// it does differently from other editors is in the server (VisualStudio.cs).
/// </summary>
[Export(typeof(ILanguageClient)), ContentType(CsxmContentType.Name)]
internal sealed class FibraLanguageClient : ILanguageClient
{
    public string Name => "Fibra";
    public IEnumerable<string>? ConfigurationSections => null;
    public object? InitializationOptions => null;
    /// <summary>The server asks for these itself.</summary>
    public IEnumerable<string>? FilesToWatch => null;
    public bool ShowNotificationOnInitializeFailed => true;

    public event AsyncEventHandler<EventArgs>? StartAsync;
    public event AsyncEventHandler<EventArgs>? StopAsync { add { } remove { } }

    public Task OnLoadedAsync() => StartAsync?.InvokeAsync(this, EventArgs.Empty) ?? Task.CompletedTask;

    public Task OnServerInitializedAsync() => Task.CompletedTask;

    public Task<InitializationFailureContext?> OnServerInitializeFailedAsync(ILanguageClientInitializationInfo state) =>
        Task.FromResult<InitializationFailureContext?>(new()
        {
            FailureMessage = $"The Fibra language server didn't start. It needs the .NET 11 SDK. {state.InitializationException?.Message}",
        });

    public Task<Connection?> ActivateAsync(CancellationToken token)
    {
        var folder = Path.GetDirectoryName(typeof(FibraLanguageClient).Assembly.Location);
        var process = Process.Start(new ProcessStartInfo("dotnet", $"\"{Path.Combine(folder, "server", "Fibra.LanguageServer.dll")}\"")
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        });
        return Task.FromResult<Connection?>(new(process.StandardOutput.BaseStream, process.StandardInput.BaseStream));
    }
}
