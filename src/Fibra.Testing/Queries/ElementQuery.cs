namespace Fibra.Testing;

/// <summary>Something to look for.</summary>
/// <param name="Description">Follows "with" in messages.</param>
/// <param name="Suggest">What to show of each element when nothing matched. Null for those that don't help.</param>
internal sealed record ElementQuery(string Description, Func<PageNode, bool> Matches, Func<PageNode, string?>? Suggest = null)
{
    public static ElementQuery Role(string role, TextMatch? name, bool includeHidden)
    {
        bool IsCandidate(PageNode node) => includeHidden || !Visibility.IsInaccessible(node);
        return new($"the role \"{role}\"{(name is null ? "" : $" and {name.Describe("name")}")}",
            node => Roles.Of(node) == role && IsCandidate(node) && name?.Matches(AccessibleName.Of(node)) != false,
            node => Roles.Of(node) is { } other && IsCandidate(node) ? $"{other} \"{AccessibleName.Of(node)}\"" : null);
    }

    public static ElementQuery Text(TextMatch text) => Visible(text.Describe("text"), node => text.Matches(TextOf.Own(node)));
    public static ElementQuery LabelText(TextMatch label) => Visible(label.Describe("label"), node => AccessibleName.LabelsOf(node).Any(l => label.Matches(TextOf.Normalize(l))));

    public static ElementQuery DisplayValue(TextMatch value) => Visible(value.Describe("value"), node =>
        node.Tag == "select" ? node.SelectedOptions.Any(option => value.Matches(TextOf.Normalize(option.TextContent))) : node.IsTextBox && value.Matches(TextOf.Normalize(node.Value)));

    public static ElementQuery Attribute(string attribute, TextMatch value) =>
        Visible(value.Describe(attribute), node => node.Attribute(attribute) is { } actual && value.Matches(TextOf.Normalize(actual)));

    /// <summary>Test ids are for what can't be found otherwise, so these can be hidden.</summary>
    public static ElementQuery TestId(string id) => new($"the data-testid \"{id}\"", node => node.Attribute("data-testid") == id);

    private static ElementQuery Visible(string description, Func<PageNode, bool> matches) => new(description, node => matches(node) && !Visibility.IsHidden(node));
}

/// <summary>A text, or a condition for it. An element without any text never matches.</summary>
internal sealed record TextMatch(string? Text, Func<string, bool>? Condition)
{
    [return: System.Diagnostics.CodeAnalysis.NotNullIfNotNull(nameof(text))]
    public static TextMatch? Of(string? text) => text is null ? null : new(TextOf.Normalize(text), null);
    public static TextMatch Of(Func<string, bool> condition) => new(null, condition);

    public bool Matches(string actual) => Condition is null ? actual == Text : actual != "" && Condition(actual);
    public string Describe(string what) => Condition is null ? $"the {what} \"{Text}\"" : $"a {what} that meets the condition";
}

/// <summary>A query found no element, or several where it should find one.</summary>
public sealed class QueryException(string message) : Exception(message);
