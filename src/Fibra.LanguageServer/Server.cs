using Fibra.LanguageServer.Features;
using Fibra.LanguageServer.Features.Emmet;
using Fibra.LanguageServer.Features.Usings;
using Fibra.LanguageServer.Fixes;
using Fibra.LanguageServer.Formatting;
using Fibra.LanguageServer.Protocol;
using Fibra.LanguageServer.Workspaces;
using StreamJsonRpc;

namespace Fibra.LanguageServer;

/// <summary>The Language Server Protocol's requests. Each finds the file and position, and leaves the work to a feature.</summary>
internal sealed class Server
{
    private static readonly TimeSpan DiagnosticsDelay = TimeSpan.FromMilliseconds(250);

    private readonly JsonRpc _rpc;
    private readonly FibraWorkspace _workspace;
    private readonly CSharpCompletion _csharpCompletion = new();
    private IReadOnlyList<string> _folders = [];
    private bool _isVisualStudio;
    private bool _editorWatchesFiles;
    private CancellationTokenSource _diagnosing = new();

    public Server(JsonRpc rpc)
    {
        _rpc = rpc;
        _workspace = new(cancel => new ProjectLoader(Log).LoadAsync(_folders, cancel));
    }

    private void Log(string message) => _ = _rpc.NotifyWithParameterObjectAsync("window/logMessage", new { type = 3, message });

    [JsonRpcMethod("initialize", UseSingleObjectParameterDeserialization = true)]
    public object Initialize(InitializeParams parameters)
    {
        var uris = parameters.WorkspaceFolders?.Select(folder => folder.Uri) ?? (parameters.RootUri is { } root ? [root] : []);
        _folders = [.. uris.Select(Conversions.ToPath).Select(FolderOf)];
        _isVisualStudio = parameters.Capabilities is { IsVisualStudio: true };
        // Visual Studio is asked whatever it says.
        _editorWatchesFiles = _isVisualStudio || parameters.Capabilities?.Workspace?.DidChangeWatchedFiles?.DynamicRegistration == true;
        return new { capabilities = Capabilities(_isVisualStudio), serverInfo = new { name = "Fibra" } };
    }

    /// <summary>Visual Studio can give the solution's file as the root.</summary>
    private static string FolderOf(string path) => File.Exists(path) ? Path.GetDirectoryName(path)! : path;

    private static readonly string[] TriggerCharacters =
        [".", "<", "/", " ", "{", .. Enumerable.Range(0, 128).Where(c => EmmetCompletion.IsTrigger((char)c)).Select(c => ((char)c).ToString())];

    private static object Capabilities(bool isVisualStudio) => new
    {
        textDocumentSync = new { openClose = true, change = 2 },
        completionProvider = new { triggerCharacters = TriggerCharacters, resolveProvider = true },
        hoverProvider = true,
        definitionProvider = true,
        referencesProvider = true,
        documentHighlightProvider = true,
        codeActionProvider = new { codeActionKinds = new[] { CodeAction.QuickFix } },
        renameProvider = new { prepareProvider = true },
        linkedEditingRangeProvider = true,
        documentFormattingProvider = true,
        documentRangeFormattingProvider = true,
        semanticTokensProvider = new { legend = new { tokenTypes = Coloring.TokenTypes, tokenModifiers = Array.Empty<string>() }, full = true },
        _vs_onAutoInsertProvider = isVisualStudio ? VisualStudio.AutoInsert : null,
    };

    [JsonRpcMethod("initialized")]
    public void Initialized()
    {
        if (_editorWatchesFiles) _ = _rpc.InvokeWithParameterObjectAsync("client/registerCapability", FileChanges.Registration);
        PublishDiagnostics();
    }

    [JsonRpcMethod("shutdown")]
    public object? Shutdown() => null;

    [JsonRpcMethod("exit")]
    public void Exit() => Environment.Exit(0);

    [JsonRpcMethod("textDocument/didOpen", UseSingleObjectParameterDeserialization = true)]
    public void DidOpen(DidOpenParams parameters)
    {
        _workspace.Open(Conversions.ToPath(parameters.TextDocument.Uri), parameters.TextDocument.Text);
        PublishDiagnostics();
    }

    [JsonRpcMethod("textDocument/didChange", UseSingleObjectParameterDeserialization = true)]
    public void DidChange(DidChangeParams parameters)
    {
        _workspace.Change(Conversions.ToPath(parameters.TextDocument.Uri), parameters.ContentChanges);
        PublishDiagnostics();
    }

    [JsonRpcMethod("textDocument/didClose", UseSingleObjectParameterDeserialization = true)]
    public Task DidClose(DidCloseParams parameters)
    {
        _workspace.Close(Conversions.ToPath(parameters.TextDocument.Uri));
        return PublishAsync(parameters.TextDocument.Uri, []);
    }

    [JsonRpcMethod("workspace/didChangeWatchedFiles", UseSingleObjectParameterDeserialization = true)]
    public void DidChangeWatchedFiles(DidChangeWatchedFilesParams parameters)
    {
        foreach (var change in parameters.Changes)
        {
            var path = Conversions.ToPath(change.Uri);
            if (!FileChanges.Matters(path, _folders, _workspace.HasFilesIn)) continue;
            if (FileChanges.IsCode(path) && change.Type == FileChangeType.Changed) _workspace.ReadFromDisk(path);
            else _workspace.Reload();
        }
        PublishDiagnostics();
    }

    /// <summary>For every open file, because a change in one can cause or fix errors in others. Waits for a pause in the typing.</summary>
    private void PublishDiagnostics()
    {
        var next = new CancellationTokenSource();
        Interlocked.Exchange(ref _diagnosing, next).Cancel();
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(DiagnosticsDelay, next.Token);
                var snapshot = await _workspace.GetSnapshotAsync(next.Token);
                foreach (var path in _workspace.OpenPaths)
                    if (snapshot.Files.TryGetValue(path, out var file)) await PublishAsync(Conversions.ToUri(path), await Diagnostics.GetAsync(snapshot, file, next.Token));
            }
            catch (OperationCanceledException) { }
            catch (Exception error) { Log(error.ToString()); }
        });
    }

    private Task PublishAsync(string uri, List<Diagnostic> diagnostics) =>
        _rpc.NotifyWithParameterObjectAsync("textDocument/publishDiagnostics", new PublishDiagnosticsParams(uri, diagnostics));

    /// <summary>Runs a request on the current code. The default for a file that belongs to no project.</summary>
    private async Task<T?> OnFile<T>(DocumentId document, Func<Snapshot, CsxFile, Task<T?>> feature, CancellationToken cancel)
    {
        var snapshot = await _workspace.GetSnapshotAsync(cancel);
        return snapshot.Files.TryGetValue(Conversions.ToPath(document.Uri), out var file) ? await feature(snapshot, file) : default;
    }

    [JsonRpcMethod("textDocument/completion", UseSingleObjectParameterDeserialization = true)]
    public Task<CompletionList?> Completion(CompletionParams parameters, CancellationToken cancel) => OnFile<CompletionList>(parameters.TextDocument, async (snapshot, file) =>
    {
        var trigger = parameters.Context is { TriggerKind: 2, TriggerCharacter: [var typed] } ? typed : (char?)null;
        var list = await Features.Completion.GetAsync(snapshot, file, file.Text.ToOffset(parameters.Position), trigger, _csharpCompletion, cancel);
        return _isVisualStudio ? VisualStudio.Indented(list, file) : list;
    }, cancel);

    [JsonRpcMethod("completionItem/resolve", UseSingleObjectParameterDeserialization = true)]
    public Task<CompletionItem> ResolveCompletion(CompletionItem item, CancellationToken cancel) => _csharpCompletion.ResolveAsync(item, cancel);

    [JsonRpcMethod("textDocument/hover", UseSingleObjectParameterDeserialization = true)]
    public Task<Hover?> Hover(PositionParams parameters, CancellationToken cancel) => OnFile(parameters.TextDocument,
        (snapshot, file) => HoverText.GetAsync(snapshot, file, file.Text.ToOffset(parameters.Position), cancel), cancel);

    [JsonRpcMethod("textDocument/definition", UseSingleObjectParameterDeserialization = true)]
    public Task<List<Location>?> Definition(PositionParams parameters, CancellationToken cancel) => OnFile<List<Location>>(parameters.TextDocument, async (snapshot, file) =>
    {
        var symbol = await SymbolFinding.FindAsync(snapshot, file, file.Text.ToOffset(parameters.Position), cancel);
        return symbol is null ? null : [.. (await SymbolFinding.DefinitionsAsync(snapshot, symbol, cancel)).Select(d => d.ToLocation())];
    }, cancel);

    [JsonRpcMethod("textDocument/references", UseSingleObjectParameterDeserialization = true)]
    public Task<List<Location>?> References(ReferenceParams parameters, CancellationToken cancel) => OnFile<List<Location>>(parameters.TextDocument, async (snapshot, file) =>
    {
        var symbol = await SymbolFinding.FindAsync(snapshot, file, file.Text.ToOffset(parameters.Position), cancel);
        if (symbol is null) return null;
        var found = await SymbolFinding.ReferencesAsync(snapshot, symbol, cancel);
        if (parameters.Context.IncludeDeclaration) found.InsertRange(0, await SymbolFinding.DeclarationsAsync(snapshot, symbol, cancel));
        return [.. found.Distinct().Select(f => f.ToLocation())];
    }, cancel);

    [JsonRpcMethod("textDocument/documentHighlight", UseSingleObjectParameterDeserialization = true)]
    public Task<List<DocumentHighlight>?> Highlight(PositionParams parameters, CancellationToken cancel) => OnFile<List<DocumentHighlight>>(parameters.TextDocument, async (snapshot, file) =>
        [.. (await Highlights.GetAsync(snapshot, file, file.Text.ToOffset(parameters.Position), cancel)).Select(span => new DocumentHighlight(file.Text.ToRange(span)))], cancel);

    [JsonRpcMethod("textDocument/prepareRename", UseSingleObjectParameterDeserialization = true)]
    public Task<PrepareRename?> PrepareRename(PositionParams parameters, CancellationToken cancel) => OnFile(parameters.TextDocument,
        (snapshot, file) => Features.Rename.PrepareAsync(snapshot, file, file.Text.ToOffset(parameters.Position), cancel), cancel);

    [JsonRpcMethod("textDocument/rename", UseSingleObjectParameterDeserialization = true)]
    public Task<WorkspaceEdit?> Rename(RenameParams parameters, CancellationToken cancel) => OnFile(parameters.TextDocument, async (snapshot, file) =>
    {
        try { return await Features.Rename.GetEditAsync(snapshot, file, file.Text.ToOffset(parameters.Position), parameters.NewName, cancel); }
        catch (ArgumentException error) { throw new LocalRpcException(error.Message) { ErrorCode = -32803 /* RequestFailed */ }; }
    }, cancel);

    [JsonRpcMethod("textDocument/linkedEditingRange", UseSingleObjectParameterDeserialization = true)]
    public Task<LinkedEditingRanges?> LinkedEditing(PositionParams parameters, CancellationToken cancel) => OnFile(parameters.TextDocument,
        (_, file) => Task.FromResult(TagEditing.LinkedNames(file, file.Text.ToOffset(parameters.Position))), cancel);

    [JsonRpcMethod("textDocument/codeAction", UseSingleObjectParameterDeserialization = true)]
    public Task<List<CodeAction>?> CodeActions(CodeActionParams parameters, CancellationToken cancel) => OnFile<List<CodeAction>>(parameters.TextDocument, async (snapshot, file) =>
    {
        // The editor asks at every move of the caret.
        if (parameters.Context is not { Diagnostics: { Length: > 0 } errors, Only: var only } || only?.Contains(CodeAction.QuickFix) == false) return [];
        return [.. await QuickFixes.GetAsync(snapshot, file, file.Text.ToSpan(parameters.Range), cancel), .. await UsingFixes.GetAsync(snapshot, file, errors, cancel)];
    }, cancel);

    [JsonRpcMethod("textDocument/formatting", UseSingleObjectParameterDeserialization = true)]
    public Task<List<TextEdit>?> Format(FormattingParams parameters, CancellationToken cancel) => OnFile<List<TextEdit>>(parameters.TextDocument, async (snapshot, file) =>
        await DocumentFormatting.GetAsync(snapshot, file, parameters.Options, parameters.Range is { } range ? file.Text.ToSpan(range) : null, cancel), cancel);

    [JsonRpcMethod("textDocument/rangeFormatting", UseSingleObjectParameterDeserialization = true)]
    public Task<List<TextEdit>?> FormatRange(FormattingParams parameters, CancellationToken cancel) => Format(parameters, cancel);

    [JsonRpcMethod("textDocument/semanticTokens/full", UseSingleObjectParameterDeserialization = true)]
    public Task<SemanticTokens?> SemanticTokens(DocumentParams parameters, CancellationToken cancel) => OnFile<SemanticTokens>(parameters.TextDocument,
        async (snapshot, file) => await Coloring.GetAsync(snapshot, file, cancel), cancel);

    /// <summary>Not in the protocol: what to insert after the "&gt;" that was just typed.</summary>
    [JsonRpcMethod("fibra/closeTag", UseSingleObjectParameterDeserialization = true)]
    public Task<string?> CloseTag(PositionParams parameters, CancellationToken cancel) => OnFile(parameters.TextDocument,
        (_, file) => Task.FromResult(TagEditing.CloseTagFor(file, file.Text.ToOffset(parameters.Position))), cancel);

    /// <summary>The same, as Visual Studio asks for it.</summary>
    [JsonRpcMethod("textDocument/_vs_onAutoInsert", UseSingleObjectParameterDeserialization = true)]
    public Task<AutoInsertion?> AutoInsert(AutoInsertParams parameters, CancellationToken cancel) => OnFile(parameters.TextDocument,
        (_, file) => Task.FromResult(VisualStudio.CloseTagAt(file, parameters.Position)), cancel);
}
