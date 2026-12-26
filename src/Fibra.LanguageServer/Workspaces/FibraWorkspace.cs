using Fibra.LanguageServer.Protocol;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace Fibra.LanguageServer.Workspaces;

/// <summary>
/// The current state of the editor's folders: the projects on disk, plus the text of the files that are open. Changes are
/// recorded at once and applied when someone asks for a snapshot, so fast typing doesn't pile up work.
/// </summary>
internal sealed class FibraWorkspace(Func<CancellationToken, Task<Solution>> load)
{
    private readonly Lock _lock = new();
    private readonly Dictionary<string, SourceText> _open = [with(Snapshot.PathComparer)];
    private readonly Dictionary<string, SourceText> _pending = [with(Snapshot.PathComparer)];
    private bool _mustLoad = true;

    private readonly SemaphoreSlim _applying = new(1);
    private Snapshot? _current;

    public IReadOnlyList<string> OpenPaths { get { lock (_lock) return [.. _open.Keys]; } }

    public void Open(string path, string text) => SetOpenText(path, SourceText.From(text));

    public void Change(string path, IEnumerable<ContentChange> changes)
    {
        SourceText? text;
        lock (_lock) if (!_open.TryGetValue(path, out text)) return;
        foreach (var change in changes)
            text = change.Range is { } range ? text.Replace(text.ToSpan(range), change.Text) : SourceText.From(change.Text);
        SetOpenText(path, text);
    }

    private void SetOpenText(string path, SourceText text)
    {
        lock (_lock) _open[path] = _pending[path] = text;
    }

    /// <summary>What's on disk counts again.</summary>
    public void Close(string path)
    {
        lock (_lock) _open.Remove(path);
        ReadFromDisk(path);
    }

    /// <summary>A file changed on disk. The editor's text wins while the file is open.</summary>
    public void ReadFromDisk(string path)
    {
        try
        {
            var text = SourceText.From(File.ReadAllText(path));
            lock (_lock) if (!_open.ContainsKey(path)) _pending[path] = text;
        }
        // Deleted, or still being written, which another change event follows.
        catch (IOException) { }
    }

    /// <summary>For changes to projects, and to which files they have.</summary>
    public void Reload()
    {
        lock (_lock) _mustLoad = true;
    }

    /// <summary>As far as known: also while the projects are being loaded.</summary>
    public bool HasFilesIn(string folder) => _current?.Solution.Projects
        .SelectMany(project => project.Documents.Concat<TextDocument>(project.AdditionalDocuments))
        .Any(document => document.FilePath is { } path && ProjectLoader.IsBelow(path, folder)) is true;

    public async Task<Snapshot> GetSnapshotAsync(CancellationToken cancel)
    {
        await _applying.WaitAsync(cancel);
        try
        {
            if (TakeMustLoad() || _current is null) await LoadAsync();
            // Not cancelled halfway: the changes have been taken, and the next request needs them too.
            foreach (var (path, text) in TakePending()) _current = await _current!.WithTextAsync(path, text, CancellationToken.None);
            return _current!;
        }
        finally { _applying.Release(); }
    }

    private async Task LoadAsync()
    {
        _current = await Snapshot.CreateAsync(await load(CancellationToken.None), CancellationToken.None);
        lock (_lock) foreach (var (path, text) in _open) _pending[path] = text;
    }

    private bool TakeMustLoad()
    {
        lock (_lock)
        {
            var mustLoad = _mustLoad;
            _mustLoad = false;
            return mustLoad;
        }
    }

    private List<KeyValuePair<string, SourceText>> TakePending()
    {
        lock (_lock)
        {
            var pending = _pending.ToList();
            _pending.Clear();
            return pending;
        }
    }
}
