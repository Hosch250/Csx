using System.Reflection;
using System.Text.Json;
using Fibra.LanguageServer.Features;
using Fibra.LanguageServer.Features.Usings;
using Fibra.LanguageServer.Fixes;
using Fibra.LanguageServer.Protocol;
using Fibra.LanguageServer.Workspaces;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;
using RoslynId = Microsoft.CodeAnalysis.DocumentId;

namespace Fibra.LanguageServer.Tests;

/// <summary>
/// Projects in memory. A file's text can mark the caret with "$$" and spans with "[|" and "|]". The library "Lib" is
/// referenced by "App". Files whose name starts with "Lib/" belong to it.
/// </summary>
internal sealed class TestWorkspace
{
    public const string GlobalUsings = """
        global using System; global using System.Collections.Generic; global using System.Linq;
        global using System.Threading.Tasks; global using Fibra; global using Fibra.Browser; global using static Fibra.State; global using static Fibra.FormHooks;
        """;

    public static readonly MetadataReference[] References =
        [.. ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Select(path => (MetadataReference)MetadataReference.CreateFromFile(path))];

    private readonly Dictionary<string, List<TextSpan>> _marks = [];
    private readonly CSharpCompletion _csharp = new();
    public Snapshot Snapshot { get; private set; }
    public CsxFile File { get; private set; }
    public int Caret { get; private set; }

    private TestWorkspace(Snapshot snapshot, CsxFile file) => (Snapshot, File) = (snapshot, file);

    public static string FullPath(string name) => Path.GetFullPath(Path.Combine(Path.GetTempPath(), "fibra-tests", name.StartsWith("Lib/") ? name : "App/" + name));

    /// <summary>One file, Test.csxm.</summary>
    public static Task<TestWorkspace> CreateAsync(string marked) => CreateAsync(("Test.csxm", marked));

    public static Task<TestWorkspace> CreateAsync(params (string Name, string Marked)[] files) => CreateAsync([], files);

    public static async Task<TestWorkspace> CreateAsync(IEnumerable<MetadataReference> packages, params (string Name, string Marked)[] files)
    {
        var solution = new AdhocWorkspace().CurrentSolution;
        var library = ProjectId.CreateNewId();
        var app = ProjectId.CreateNewId();
        solution = AddProject(solution, library, "Lib");
        solution = AddProject(solution, app, "App").AddProjectReference(app, new(library)).AddMetadataReferences(app, packages);

        var marks = new Dictionary<string, List<TextSpan>>();
        var caret = (Path: FullPath(files[0].Name), Position: 0);
        foreach (var (name, marked) in files)
        {
            var path = FullPath(name);
            var (text, position, spans) = ReadMarks(marked);
            marks[path] = spans;
            if (position is not null) caret = (path, position.Value);
            var id = RoslynId.CreateNewId(name.StartsWith("Lib/") ? library : app);
            solution = name == ".editorconfig" ? solution.AddAnalyzerConfigDocument(id, name, SourceText.From(text), filePath: path) : Snapshot.IsCsxm(name) || name.EndsWith(".css")
                ? solution.AddAdditionalDocument(id, Path.GetFileName(name), SourceText.From(text), filePath: path)
                : solution.AddDocument(id, Path.GetFileName(name), SourceText.From(text), filePath: path);
        }

        var snapshot = await Snapshot.CreateAsync(solution, default);
        var workspace = new TestWorkspace(snapshot, snapshot.Files[caret.Path]) { Caret = caret.Position };
        foreach (var (path, spans) in marks) workspace._marks[path] = spans;
        return workspace;
    }

    private static Solution AddProject(Solution solution, ProjectId id, string name)
    {
        var settings = $"is_global = true\nbuild_property.RootNamespace = {name}\nbuild_property.ProjectDir = {FullPath(name == "Lib" ? "Lib/" : "")}\n"
            // So that [Lazy] can be tested in both kinds of projects.
            + $"build_property.FibraSplitsLazyCode = {name == "App"}\n";
        return solution.AddProject(ProjectInfo.Create(id, VersionStamp.Default, name, name, LanguageNames.CSharp,
                compilationOptions: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable),
                parseOptions: new CSharpParseOptions(LanguageVersion.Preview), metadataReferences: References,
                analyzerReferences: [new AnalyzerFileReference(Path.GetFullPath("Fibra.Generator.dll"), new NoLoading())]))
            .AddDocument(RoslynId.CreateNewId(id), "Usings.cs", GlobalUsings)
            .AddAnalyzerConfigDocument(RoslynId.CreateNewId(id), "Settings.editorconfig", SourceText.From(settings), filePath: FullPath($"{name}.editorconfig"));
    }

    public static (string Text, int? Caret, List<TextSpan> Spans) ReadMarks(string marked)
    {
        int? caret = null;
        var starts = new Stack<int>();
        var spans = new List<TextSpan>();
        var text = new System.Text.StringBuilder();
        for (var i = 0; i < marked.Length; i++)
        {
            var mark = i + 1 < marked.Length ? marked.Substring(i, 2) : "";
            if (mark == "$$") caret = text.Length;
            else if (mark == "[|") starts.Push(text.Length);
            else if (mark == "|]") spans.Add(TextSpan.FromBounds(starts.Pop(), text.Length));
            else { text.Append(marked[i]); continue; }
            i++;
        }
        return (text.ToString(), caret, spans);
    }

    /// <summary>Types over the file: replaces its whole text, with a new caret.</summary>
    public async Task ChangeAsync(string name, string marked)
    {
        var (text, caret, spans) = ReadMarks(marked);
        var path = FullPath(name);
        Snapshot = await Snapshot.WithTextAsync(path, SourceText.From(text), default);
        _marks[path] = spans;
        File = Snapshot.Files[File.Path];
        if (caret is not null) (File, Caret) = (Snapshot.Files[path], caret.Value);
    }

    public async Task<IReadOnlyList<CompletionItem>> CompleteAsync(char? trigger = null) => (await CompletionListAsync(trigger)).Items;

    public async Task<CompletionList> CompletionListAsync(char? trigger = null) =>
        await Completion.GetAsync(Snapshot, File, Caret, trigger, _csharp, default);

    /// <summary>The file's text after choosing an item, with "$1" and "$0" where a snippet has them.</summary>
    public async Task<string> CompleteWithAsync(string label)
    {
        var item = (await CompleteAsync()).First(i => i.Label == label);
        return Apply([item.TextEdit!, .. item.AdditionalTextEdits ?? []]);
    }

    /// <summary>The file's text after each quick fix that is offered for its errors, by title.</summary>
    public async Task<Dictionary<string, string>> FixAsync()
    {
        var errors = (await Diagnostics.GetAsync(Snapshot, File, default)).Select(d => JsonSerializer.SerializeToElement(d, JsonSerializerOptions.Web));
        return (await UsingFixes.GetAsync(Snapshot, File, errors, default)).ToDictionary(fix => fix.Title, fix => Apply(Assert.Single(fix.Edit.Changes).Value));
    }

    public string Apply(IEnumerable<TextEdit> edits) =>
        File.Text.WithChanges(edits.Select(e => new TextChange(File.Text.ToSpan(e.Range), e.NewText)).OrderBy(c => c.Span.Start)).ToString();

    public async Task<List<string>> DiagnosticsAsync() =>
        [.. (await Diagnostics.GetAsync(Snapshot, File, default)).Select(d => $"{d.Code} '{File.Text.ToString(File.Text.ToSpan(d.Range))}' {d.Message}")];

    public Task<List<CodeAction>> FixesAsync() => QuickFixes.GetAsync(Snapshot, File, new(Caret, 0), default);

    /// <summary>The file's text after a quick fix at the caret.</summary>
    public string Apply(CodeAction fix) =>
        File.Text.WithChanges(Assert.Single(fix.Edit.Changes).Value.Select(e => new TextChange(File.Text.ToSpan(e.Range), e.NewText)).OrderBy(c => c.Span.Start)).ToString();

    /// <summary>Checks spans against the marked ones, in every file.</summary>
    public void ExpectMarked(IEnumerable<(string Path, TextSpan Span)> actual) => Assert.Equal(
        _marks.SelectMany(m => m.Value.Select(span => Describe(m.Key, span))).Order(),
        actual.Select(a => Describe(a.Path, a.Span)).Order());

    private static string Describe(string path, TextSpan span) => $"{Path.GetFileName(path)} {span.Start}-{span.End}";

    /// <summary>All files after a rename, by name.</summary>
    public async Task<Dictionary<string, string>> RenameAsync(string newName)
    {
        var edit = await Rename.GetEditAsync(Snapshot, File, Caret, newName, default);
        var changed = new Dictionary<string, string>();
        foreach (var (uri, edits) in edit!.Changes)
        {
            var path = Conversions.ToPath(uri);
            var text = Snapshot.Files[path].Text;
            changed[Path.GetFileName(path)] = text.WithChanges(edits.Select(e => new TextChange(text.ToSpan(e.Range), e.NewText)).OrderBy(c => c.Span.Start)).ToString();
        }
        return changed;
    }

    private sealed class NoLoading : IAnalyzerAssemblyLoader
    {
        public void AddDependencyLocation(string fullPath) { }
        public Assembly LoadFromPath(string fullPath) => throw new InvalidOperationException("The server must use its own generators.");
    }
}
