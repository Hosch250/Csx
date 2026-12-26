using System.Diagnostics;
using Fibra.Testing.Pages;
using Fibra.Testing.Queries;

namespace Fibra.Testing;

public abstract partial class TestQueries
{
    private const int MaxSuggestions = 20;
    private const int MaxHtmlLength = 7000;
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(10);

    private protected TestQueries() { }

    internal abstract TestScreen Screen { get; }
    /// <summary>The queries look in it, not at the element itself.</summary>
    internal abstract PageNode Scope { get; }

    private TestElement Get(ElementQuery query) => QueryAll(query) switch
    {
        [] => throw NotFound(query),
        [var element] => element,
        var several => throw TooMany(query, several),
    };

    private TestElement? Query(ElementQuery query) => QueryAll(query) switch
    {
        [] => null,
        [var element] => element,
        var several => throw TooMany(query, several),
    };

    private List<TestElement> GetAll(ElementQuery query) => QueryAll(query) is { Count: > 0 } elements ? elements : throw NotFound(query);

    private List<TestElement> QueryAll(ElementQuery query)
    {
        Screen.Settle();
        return [.. Scope.Elements.Where(query.Matches).Select(node => new TestElement(Screen, node))];
    }

    private async Task<TestElement> FindAsync(ElementQuery query)
    {
        TestElement? element = null;
        await WaitFor(() => element = Get(query));
        return element!;
    }

    /// <summary>Waits until the code runs without an exception, for example an assertion. Throws its last one after <see cref="TestScreen.Timeout"/>.</summary>
    public async Task WaitFor(Action assertion)
    {
        var start = Stopwatch.GetTimestamp();
        while (true)
        {
            Screen.Settle();
            try
            {
                assertion();
                return;
            }
            catch (Exception error) when (error != Screen.Page.Failure && (Debugger.IsAttached || Stopwatch.GetElapsedTime(start) < Screen.Timeout)) { }
            await Task.Delay(PollInterval);
        }
    }

    private QueryException NotFound(ElementQuery query)
    {
        var others = query.Suggest is null ? [] : Scope.Elements.Select(query.Suggest).OfType<string>().Distinct().Take(MaxSuggestions).ToList();
        var suggestions = others.Count == 0 ? "" : $"\n\nThese are there:\n  {string.Join("\n  ", others)}";
        return new($"There's no element with {query.Description}.{suggestions}\n\n{Describe()}");
    }

    private QueryException TooMany(ElementQuery query, List<TestElement> elements) => new(
        $"There are {elements.Count} elements with {query.Description}, instead of one:\n  {string.Join("\n  ", elements.Select(e => HtmlWriter.Outer(e.Node)))}\n\n{Describe()}");

    private string Describe()
    {
        var html = ToString()!;
        return $"The {(this is TestScreen ? "page" : "element to look in")}:\n{(html.Length > MaxHtmlLength ? html[..MaxHtmlLength] + "\n…" : html)}";
    }
}
