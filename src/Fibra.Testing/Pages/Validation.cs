using System.Text.RegularExpressions;

namespace Fibra.Testing.Pages;

/// <summary>The checks that keep a browser from submitting a form. Not all of them: no steps, and no lengths.</summary>
internal static partial class Validation
{
    [GeneratedRegex(@"^[^@\s]+@[^@\s]+$")]
    private static partial Regex Email { get; }

    public static bool IsValid(PageNode field)
    {
        if (field.IsDisabled || field.Attributes.ContainsKey("readonly") || field.Tag == "button" || field.IsSubmitButton) return true;
        if (IsEmpty(field)) return !field.Attributes.ContainsKey("required");
        if (field.Tag != "input") return true;
        return (field.Attribute("pattern") is not { } pattern || Regex.IsMatch(field.Value, $"^(?:{pattern})$"))
            && field.Type switch
            {
                "email" => Email.IsMatch(field.Value),
                "url" => Uri.TryCreate(field.Value, UriKind.Absolute, out _),
                "number" or "range" => IsInRange(field),
                _ => true,
            };
    }

    private static bool IsEmpty(PageNode field)
    {
        if (field.Type == "file") return field.Files.Count == 0;
        if (!field.IsCheckable) return field.Value == "";
        if (field.Type == "checkbox" || field.Attribute("name") is not { } name) return !field.IsChecked;
        // One radio button of the group is enough.
        return !field.Top.Elements.Any(e => e.IsCheckable && e.IsChecked && e.Attribute("name") == name && e.Form == field.Form);
    }

    private static bool IsInRange(PageNode field) => ToNumber(field.Value) is { } value
        && !(value < ToNumber(field.Attribute("min"))) && !(value > ToNumber(field.Attribute("max")));

    private static double? ToNumber(string? text) =>
        double.TryParse(text, System.Globalization.CultureInfo.InvariantCulture, out var number) ? number : null;
}
