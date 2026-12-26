# Fibra.Testing

Part of [Fibra](https://github.com/Hosch250/Fibra): React-style components in C#, with markup in `.csxm` files, running in the browser on .NET WebAssembly.

This tests components without a browser, and finds elements as React Testing Library does. Tests are `.csxm` files in an xUnit, NUnit or MSTest project:

```csharp
public class CounterTests {
  [Fact]
  public void CountsClicks() {
    var screen = Render(<Counter/>);
    screen.GetByRole("button", name: "Click me").Click();
    Assert.Equal("Current count: 1", screen.GetByText(t => t.StartsWith("Current")).Text);
  }
}
```

The test project needs `Fibra.Sdk` too.

[The guide](https://github.com/Hosch250/Fibra/blob/main/docs/guide.md#test-your-components) has the details.
