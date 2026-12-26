using Fibra.Browser;

namespace Fibra.Testing.Pages;

/// <summary>A JavaScript object in the page of a test. A function in a property can be called.</summary>
internal class PageObject(string name) : IJsObject
{
    private readonly Dictionary<string, object?> _properties = [];

    /// <summary>For error messages, such as "window.navigator".</summary>
    public string Name { get; } = name;

    public object? this[string property] { init => _properties[property] = FromCSharp(value); }

    /// <summary>Null, like JavaScript's undefined, when there's no such property.</summary>
    public virtual object? Get(string property) => _properties.GetValueOrDefault(property);
    public virtual void Set(string property, object? value) => _properties[property] = FromCSharp(value);

    public object? Call(string method, params object?[] arguments)
    {
        var values = Js.TrimArguments(arguments).Select(FromCSharp).ToArray();
        return _properties.GetValueOrDefault(method) is Func<object?[], object?> function ? FromCSharp(function(values)) : Invoke(method, values);
    }

    public async Task<object?> CallAsync(string method, params object?[] arguments)
    {
        var result = Call(method, arguments);
        return result is Task<object?> task ? await task : result;
    }

    /// <summary>The property can hold a promise, or the value itself.</summary>
    public async Task<object?> GetAsync(string property) => Get(property) is Task<object?> task ? await task : Get(property);

    protected virtual object? Invoke(string method, object?[] arguments) => throw new NotSupportedException(
        $"The page of a test has no {Name}.{method}(). Stand-ins can be added to global objects before rendering, such as screen.Stub(\"navigator.share\", arguments => null).");

    private static PageObject Of(IReadOnlyDictionary<string, object?> properties)
    {
        var result = new PageObject("object");
        foreach (var (name, value) in properties) result.Set(name, value);
        return result;
    }

    /// <summary>JavaScript only has one type of number, and doesn't know the C# wrappers. Here, null is "undefined" too.</summary>
    private static object? FromCSharp(object? value) => value switch
    {
        JsObject wrapper => wrapper.Handle,
        _ when value == Js.Undefined => null,
        IReadOnlyDictionary<string, object?> properties => Of(properties),
        int or long or float or decimal => Convert.ToDouble(value, System.Globalization.CultureInfo.InvariantCulture),
        _ => value,
    };
}

/// <summary>An array or a live collection.</summary>
internal sealed class PageList(IEnumerable<object?> items) : IJsObject
{
    private readonly object?[] _items = [.. items];

    public object? Get(string property) => property == "length" ? (double)_items.Length : int.TryParse(property, out var index) ? _items.ElementAtOrDefault(index) : null;
    public void Set(string property, object? value) => throw new NotSupportedException("Lists of a page are read-only.");
    public object? Call(string method, params object?[] arguments) => throw new NotSupportedException($"The page of a test has no {method}() on lists.");
    public Task<object?> GetAsync(string property) => Task.FromResult(Get(property));
    public Task<object?> CallAsync(string method, params object?[] arguments) => Task.FromResult(Call(method, arguments));
}
