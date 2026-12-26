using System.Text.RegularExpressions;

namespace Fibra.Testing.Pages;

/// <summary>The CSS selectors that components use in Closest, Matches and QuerySelector: everything but + and ~, and few pseudo-classes.</summary>
internal sealed partial class Selector
{
    private sealed record Step(Func<PageNode, bool> Matches, bool IsChild);

    private readonly List<List<Step>> _alternatives = [];

    [GeneratedRegex("""\G(?:(?<space>\s*(?<combinator>[>,])\s*|\s+)|(?<kind>[.#:]?)(?<name>[\w-]+|\*)|\[\s*(?<attribute>[\w:-]+)\s*(?:(?<operator>[~^$*]?=)\s*(?:"(?<value>[^"]*)"|'(?<value>[^']*)'|(?<value>[^\]\s]+))\s*)?\])""")]
    private static partial Regex Token();

    public static Selector Parse(string text)
    {
        var selector = new Selector();
        var steps = new List<Step>();
        var tests = new List<Func<PageNode, bool>>();
        var isChild = false;
        var trimmed = text.Trim();

        void EndStep()
        {
            if (tests.Count == 0) throw new NotSupportedException($"The page of a test can't read the selector \"{text}\".");
            var all = tests.ToArray();
            steps.Add(new(node => all.All(test => test(node)), isChild));
            tests.Clear();
        }

        for (var position = 0; position < trimmed.Length;)
        {
            var token = Token().Match(trimmed, position);
            if (!token.Success) throw new NotSupportedException($"The page of a test can't read the selector \"{text}\".");
            position += token.Length;
            if (!token.Groups["space"].Success)
            {
                tests.Add(TestOf(token, text));
                continue;
            }
            EndStep();
            isChild = token.Groups["combinator"].Value == ">";
            if (token.Groups["combinator"].Value != ",") continue;
            selector._alternatives.Add(steps);
            steps = [];
        }
        EndStep();
        selector._alternatives.Add(steps);
        return selector;
    }

    private static Func<PageNode, bool> TestOf(Match token, string text)
    {
        var name = token.Groups["name"].Value;
        if (token.Groups["attribute"].Success) return AttributeTest(token.Groups["attribute"].Value, token.Groups["operator"].Value, token.Groups["value"].Value);
        return (token.Groups["kind"].Value, name) switch
        {
            ("", "*") => _ => true,
            ("", _) => node => string.Equals(node.Tag, name, StringComparison.OrdinalIgnoreCase),
            (".", _) => node => WordsOf(node.Attribute("class")).Contains(name),
            ("#", _) => node => node.Attribute("id") == name,
            (_, "checked") => node => node.IsCheckable ? node.IsChecked : node.Closest("select")?.SelectedOptions.Contains(node) == true,
            (_, "disabled") => node => node.IsDisabled,
            (_, "enabled") => node => node.IsField && !node.IsDisabled,
            (_, "focus") => node => Page.Current.Document.Active == node,
            (_, "first-child") => node => node.Parent?.Children.First(c => c.Tag != "") == node,
            (_, "last-child") => node => node.Parent?.Children.Last(c => c.Tag != "") == node,
            _ => throw new NotSupportedException($"The page of a test doesn't know :{name} in the selector \"{text}\"."),
        };
    }

    private static Func<PageNode, bool> AttributeTest(string name, string comparison, string value) => node => node.Attribute(name) is { } actual && comparison switch
    {
        "" => true,
        "=" => actual == value,
        "^=" => value != "" && actual.StartsWith(value, StringComparison.Ordinal),
        "$=" => value != "" && actual.EndsWith(value, StringComparison.Ordinal),
        "*=" => value != "" && actual.Contains(value),
        _ => WordsOf(actual).Contains(value),
    };

    private static string[] WordsOf(string? text) => (text ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

    public bool Matches(PageNode node) => _alternatives.Any(steps => Matches(node, steps, steps.Count - 1));

    private static bool Matches(PageNode? node, List<Step> steps, int last)
    {
        if (node is null || node.Tag == "" || !steps[last].Matches(node)) return false;
        if (last == 0) return true;
        return steps[last].IsChild ? Matches(node.Parent, steps, last - 1) : node.Path.Skip(1).Any(above => Matches(above, steps, last - 1));
    }
}
