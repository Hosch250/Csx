using Fibra.Testing.Queries;

namespace Fibra.Testing;

/// <summary>
/// Finds elements the way that a person does, like React Testing Library. Prefer them in this order: role, label, text,
/// and a test id only when nothing else works.
/// <list type="bullet">
/// <item>GetBy returns the one element that matches, and throws when there's none, or more than one.</item>
/// <item>QueryBy returns null when there's none, to check that something isn't there.</item>
/// <item>GetAllBy returns all of them and throws when there's none. QueryAllBy returns an empty list then.</item>
/// <item>FindBy waits until the element is there, for what comes after a request or a timer.</item>
/// </list>
/// Texts have to match completely, apart from white space. Pass a condition for anything else. Hidden elements are
/// skipped, except by test id. Hiding by a class in a CSS file doesn't count, because tests don't load those.
/// </summary>
public abstract partial class TestQueries
{
    /// <summary>By what it is to a screen reader, such as "button", "link", "textbox", "checkbox", "heading" or "listitem", and what it's called there.</summary>
    public TestElement GetByRole(string role, string? name = null, bool includeHidden = false) => Get(ElementQuery.Role(role, TextMatch.Of(name), includeHidden));
    /// <inheritdoc cref="GetByRole(string, string?, bool)"/>
    public TestElement GetByRole(string role, Func<string, bool> name, bool includeHidden = false) => Get(ElementQuery.Role(role, TextMatch.Of(name), includeHidden));
    /// <summary>By what it is to a screen reader, such as "button", "link", "textbox", "checkbox", "heading" or "listitem", and what it's called there.</summary>
    public TestElement? QueryByRole(string role, string? name = null, bool includeHidden = false) => Query(ElementQuery.Role(role, TextMatch.Of(name), includeHidden));
    /// <inheritdoc cref="QueryByRole(string, string?, bool)"/>
    public TestElement? QueryByRole(string role, Func<string, bool> name, bool includeHidden = false) => Query(ElementQuery.Role(role, TextMatch.Of(name), includeHidden));
    /// <summary>By what it is to a screen reader, such as "button", "link", "textbox", "checkbox", "heading" or "listitem", and what it's called there.</summary>
    public IReadOnlyList<TestElement> GetAllByRole(string role, string? name = null, bool includeHidden = false) => GetAll(ElementQuery.Role(role, TextMatch.Of(name), includeHidden));
    /// <inheritdoc cref="GetAllByRole(string, string?, bool)"/>
    public IReadOnlyList<TestElement> GetAllByRole(string role, Func<string, bool> name, bool includeHidden = false) => GetAll(ElementQuery.Role(role, TextMatch.Of(name), includeHidden));
    /// <summary>By what it is to a screen reader, such as "button", "link", "textbox", "checkbox", "heading" or "listitem", and what it's called there.</summary>
    public IReadOnlyList<TestElement> QueryAllByRole(string role, string? name = null, bool includeHidden = false) => QueryAll(ElementQuery.Role(role, TextMatch.Of(name), includeHidden));
    /// <inheritdoc cref="QueryAllByRole(string, string?, bool)"/>
    public IReadOnlyList<TestElement> QueryAllByRole(string role, Func<string, bool> name, bool includeHidden = false) => QueryAll(ElementQuery.Role(role, TextMatch.Of(name), includeHidden));
    /// <summary>By what it is to a screen reader, such as "button", "link", "textbox", "checkbox", "heading" or "listitem", and what it's called there.</summary>
    public Task<TestElement> FindByRole(string role, string? name = null, bool includeHidden = false) => FindAsync(ElementQuery.Role(role, TextMatch.Of(name), includeHidden));
    /// <inheritdoc cref="FindByRole(string, string?, bool)"/>
    public Task<TestElement> FindByRole(string role, Func<string, bool> name, bool includeHidden = false) => FindAsync(ElementQuery.Role(role, TextMatch.Of(name), includeHidden));

    /// <summary>By its text directly in it, not in an element inside it.</summary>
    public TestElement GetByText(string text) => Get(ElementQuery.Text(TextMatch.Of(text)));
    /// <inheritdoc cref="GetByText(string)"/>
    public TestElement GetByText(Func<string, bool> text) => Get(ElementQuery.Text(TextMatch.Of(text)));
    /// <summary>By its text directly in it, not in an element inside it.</summary>
    public TestElement? QueryByText(string text) => Query(ElementQuery.Text(TextMatch.Of(text)));
    /// <inheritdoc cref="QueryByText(string)"/>
    public TestElement? QueryByText(Func<string, bool> text) => Query(ElementQuery.Text(TextMatch.Of(text)));
    /// <summary>By its text directly in it, not in an element inside it.</summary>
    public IReadOnlyList<TestElement> GetAllByText(string text) => GetAll(ElementQuery.Text(TextMatch.Of(text)));
    /// <inheritdoc cref="GetAllByText(string)"/>
    public IReadOnlyList<TestElement> GetAllByText(Func<string, bool> text) => GetAll(ElementQuery.Text(TextMatch.Of(text)));
    /// <summary>By its text directly in it, not in an element inside it.</summary>
    public IReadOnlyList<TestElement> QueryAllByText(string text) => QueryAll(ElementQuery.Text(TextMatch.Of(text)));
    /// <inheritdoc cref="QueryAllByText(string)"/>
    public IReadOnlyList<TestElement> QueryAllByText(Func<string, bool> text) => QueryAll(ElementQuery.Text(TextMatch.Of(text)));
    /// <summary>By its text directly in it, not in an element inside it.</summary>
    public Task<TestElement> FindByText(string text) => FindAsync(ElementQuery.Text(TextMatch.Of(text)));
    /// <inheritdoc cref="FindByText(string)"/>
    public Task<TestElement> FindByText(Func<string, bool> text) => FindAsync(ElementQuery.Text(TextMatch.Of(text)));

    /// <summary>By its label, or its aria-label or aria-labelledby.</summary>
    public TestElement GetByLabelText(string label) => Get(ElementQuery.LabelText(TextMatch.Of(label)));
    /// <inheritdoc cref="GetByLabelText(string)"/>
    public TestElement GetByLabelText(Func<string, bool> label) => Get(ElementQuery.LabelText(TextMatch.Of(label)));
    /// <summary>By its label, or its aria-label or aria-labelledby.</summary>
    public TestElement? QueryByLabelText(string label) => Query(ElementQuery.LabelText(TextMatch.Of(label)));
    /// <inheritdoc cref="QueryByLabelText(string)"/>
    public TestElement? QueryByLabelText(Func<string, bool> label) => Query(ElementQuery.LabelText(TextMatch.Of(label)));
    /// <summary>By its label, or its aria-label or aria-labelledby.</summary>
    public IReadOnlyList<TestElement> GetAllByLabelText(string label) => GetAll(ElementQuery.LabelText(TextMatch.Of(label)));
    /// <inheritdoc cref="GetAllByLabelText(string)"/>
    public IReadOnlyList<TestElement> GetAllByLabelText(Func<string, bool> label) => GetAll(ElementQuery.LabelText(TextMatch.Of(label)));
    /// <summary>By its label, or its aria-label or aria-labelledby.</summary>
    public IReadOnlyList<TestElement> QueryAllByLabelText(string label) => QueryAll(ElementQuery.LabelText(TextMatch.Of(label)));
    /// <inheritdoc cref="QueryAllByLabelText(string)"/>
    public IReadOnlyList<TestElement> QueryAllByLabelText(Func<string, bool> label) => QueryAll(ElementQuery.LabelText(TextMatch.Of(label)));
    /// <summary>By its label, or its aria-label or aria-labelledby.</summary>
    public Task<TestElement> FindByLabelText(string label) => FindAsync(ElementQuery.LabelText(TextMatch.Of(label)));
    /// <inheritdoc cref="FindByLabelText(string)"/>
    public Task<TestElement> FindByLabelText(Func<string, bool> label) => FindAsync(ElementQuery.LabelText(TextMatch.Of(label)));

    /// <summary>By its placeholder.</summary>
    public TestElement GetByPlaceholderText(string placeholder) => Get(ElementQuery.Attribute("placeholder", TextMatch.Of(placeholder)));
    /// <inheritdoc cref="GetByPlaceholderText(string)"/>
    public TestElement GetByPlaceholderText(Func<string, bool> placeholder) => Get(ElementQuery.Attribute("placeholder", TextMatch.Of(placeholder)));
    /// <summary>By its placeholder.</summary>
    public TestElement? QueryByPlaceholderText(string placeholder) => Query(ElementQuery.Attribute("placeholder", TextMatch.Of(placeholder)));
    /// <inheritdoc cref="QueryByPlaceholderText(string)"/>
    public TestElement? QueryByPlaceholderText(Func<string, bool> placeholder) => Query(ElementQuery.Attribute("placeholder", TextMatch.Of(placeholder)));
    /// <summary>By its placeholder.</summary>
    public IReadOnlyList<TestElement> GetAllByPlaceholderText(string placeholder) => GetAll(ElementQuery.Attribute("placeholder", TextMatch.Of(placeholder)));
    /// <inheritdoc cref="GetAllByPlaceholderText(string)"/>
    public IReadOnlyList<TestElement> GetAllByPlaceholderText(Func<string, bool> placeholder) => GetAll(ElementQuery.Attribute("placeholder", TextMatch.Of(placeholder)));
    /// <summary>By its placeholder.</summary>
    public IReadOnlyList<TestElement> QueryAllByPlaceholderText(string placeholder) => QueryAll(ElementQuery.Attribute("placeholder", TextMatch.Of(placeholder)));
    /// <inheritdoc cref="QueryAllByPlaceholderText(string)"/>
    public IReadOnlyList<TestElement> QueryAllByPlaceholderText(Func<string, bool> placeholder) => QueryAll(ElementQuery.Attribute("placeholder", TextMatch.Of(placeholder)));
    /// <summary>By its placeholder.</summary>
    public Task<TestElement> FindByPlaceholderText(string placeholder) => FindAsync(ElementQuery.Attribute("placeholder", TextMatch.Of(placeholder)));
    /// <inheritdoc cref="FindByPlaceholderText(string)"/>
    public Task<TestElement> FindByPlaceholderText(Func<string, bool> placeholder) => FindAsync(ElementQuery.Attribute("placeholder", TextMatch.Of(placeholder)));

    /// <summary>By its value: what a text box holds, or the text of a selected option.</summary>
    public TestElement GetByDisplayValue(string value) => Get(ElementQuery.DisplayValue(TextMatch.Of(value)));
    /// <inheritdoc cref="GetByDisplayValue(string)"/>
    public TestElement GetByDisplayValue(Func<string, bool> value) => Get(ElementQuery.DisplayValue(TextMatch.Of(value)));
    /// <summary>By its value: what a text box holds, or the text of a selected option.</summary>
    public TestElement? QueryByDisplayValue(string value) => Query(ElementQuery.DisplayValue(TextMatch.Of(value)));
    /// <inheritdoc cref="QueryByDisplayValue(string)"/>
    public TestElement? QueryByDisplayValue(Func<string, bool> value) => Query(ElementQuery.DisplayValue(TextMatch.Of(value)));
    /// <summary>By its value: what a text box holds, or the text of a selected option.</summary>
    public IReadOnlyList<TestElement> GetAllByDisplayValue(string value) => GetAll(ElementQuery.DisplayValue(TextMatch.Of(value)));
    /// <inheritdoc cref="GetAllByDisplayValue(string)"/>
    public IReadOnlyList<TestElement> GetAllByDisplayValue(Func<string, bool> value) => GetAll(ElementQuery.DisplayValue(TextMatch.Of(value)));
    /// <summary>By its value: what a text box holds, or the text of a selected option.</summary>
    public IReadOnlyList<TestElement> QueryAllByDisplayValue(string value) => QueryAll(ElementQuery.DisplayValue(TextMatch.Of(value)));
    /// <inheritdoc cref="QueryAllByDisplayValue(string)"/>
    public IReadOnlyList<TestElement> QueryAllByDisplayValue(Func<string, bool> value) => QueryAll(ElementQuery.DisplayValue(TextMatch.Of(value)));
    /// <summary>By its value: what a text box holds, or the text of a selected option.</summary>
    public Task<TestElement> FindByDisplayValue(string value) => FindAsync(ElementQuery.DisplayValue(TextMatch.Of(value)));
    /// <inheritdoc cref="FindByDisplayValue(string)"/>
    public Task<TestElement> FindByDisplayValue(Func<string, bool> value) => FindAsync(ElementQuery.DisplayValue(TextMatch.Of(value)));

    /// <summary>By its alt text.</summary>
    public TestElement GetByAltText(string alt) => Get(ElementQuery.Attribute("alt", TextMatch.Of(alt)));
    /// <inheritdoc cref="GetByAltText(string)"/>
    public TestElement GetByAltText(Func<string, bool> alt) => Get(ElementQuery.Attribute("alt", TextMatch.Of(alt)));
    /// <summary>By its alt text.</summary>
    public TestElement? QueryByAltText(string alt) => Query(ElementQuery.Attribute("alt", TextMatch.Of(alt)));
    /// <inheritdoc cref="QueryByAltText(string)"/>
    public TestElement? QueryByAltText(Func<string, bool> alt) => Query(ElementQuery.Attribute("alt", TextMatch.Of(alt)));
    /// <summary>By its alt text.</summary>
    public IReadOnlyList<TestElement> GetAllByAltText(string alt) => GetAll(ElementQuery.Attribute("alt", TextMatch.Of(alt)));
    /// <inheritdoc cref="GetAllByAltText(string)"/>
    public IReadOnlyList<TestElement> GetAllByAltText(Func<string, bool> alt) => GetAll(ElementQuery.Attribute("alt", TextMatch.Of(alt)));
    /// <summary>By its alt text.</summary>
    public IReadOnlyList<TestElement> QueryAllByAltText(string alt) => QueryAll(ElementQuery.Attribute("alt", TextMatch.Of(alt)));
    /// <inheritdoc cref="QueryAllByAltText(string)"/>
    public IReadOnlyList<TestElement> QueryAllByAltText(Func<string, bool> alt) => QueryAll(ElementQuery.Attribute("alt", TextMatch.Of(alt)));
    /// <summary>By its alt text.</summary>
    public Task<TestElement> FindByAltText(string alt) => FindAsync(ElementQuery.Attribute("alt", TextMatch.Of(alt)));
    /// <inheritdoc cref="FindByAltText(string)"/>
    public Task<TestElement> FindByAltText(Func<string, bool> alt) => FindAsync(ElementQuery.Attribute("alt", TextMatch.Of(alt)));

    /// <summary>By its title.</summary>
    public TestElement GetByTitle(string title) => Get(ElementQuery.Attribute("title", TextMatch.Of(title)));
    /// <inheritdoc cref="GetByTitle(string)"/>
    public TestElement GetByTitle(Func<string, bool> title) => Get(ElementQuery.Attribute("title", TextMatch.Of(title)));
    /// <summary>By its title.</summary>
    public TestElement? QueryByTitle(string title) => Query(ElementQuery.Attribute("title", TextMatch.Of(title)));
    /// <inheritdoc cref="QueryByTitle(string)"/>
    public TestElement? QueryByTitle(Func<string, bool> title) => Query(ElementQuery.Attribute("title", TextMatch.Of(title)));
    /// <summary>By its title.</summary>
    public IReadOnlyList<TestElement> GetAllByTitle(string title) => GetAll(ElementQuery.Attribute("title", TextMatch.Of(title)));
    /// <inheritdoc cref="GetAllByTitle(string)"/>
    public IReadOnlyList<TestElement> GetAllByTitle(Func<string, bool> title) => GetAll(ElementQuery.Attribute("title", TextMatch.Of(title)));
    /// <summary>By its title.</summary>
    public IReadOnlyList<TestElement> QueryAllByTitle(string title) => QueryAll(ElementQuery.Attribute("title", TextMatch.Of(title)));
    /// <inheritdoc cref="QueryAllByTitle(string)"/>
    public IReadOnlyList<TestElement> QueryAllByTitle(Func<string, bool> title) => QueryAll(ElementQuery.Attribute("title", TextMatch.Of(title)));
    /// <summary>By its title.</summary>
    public Task<TestElement> FindByTitle(string title) => FindAsync(ElementQuery.Attribute("title", TextMatch.Of(title)));
    /// <inheritdoc cref="FindByTitle(string)"/>
    public Task<TestElement> FindByTitle(Func<string, bool> title) => FindAsync(ElementQuery.Attribute("title", TextMatch.Of(title)));

    /// <summary>By its data-testid.</summary>
    public TestElement GetByTestId(string id) => Get(ElementQuery.TestId(id));
    /// <summary>By its data-testid.</summary>
    public TestElement? QueryByTestId(string id) => Query(ElementQuery.TestId(id));
    /// <summary>By its data-testid.</summary>
    public IReadOnlyList<TestElement> GetAllByTestId(string id) => GetAll(ElementQuery.TestId(id));
    /// <summary>By its data-testid.</summary>
    public IReadOnlyList<TestElement> QueryAllByTestId(string id) => QueryAll(ElementQuery.TestId(id));
    /// <summary>By its data-testid.</summary>
    public Task<TestElement> FindByTestId(string id) => FindAsync(ElementQuery.TestId(id));
}
