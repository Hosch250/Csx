# Fibra.Sdk

Part of [Fibra](https://github.com/Hosch250/Fibra): React-style components in C#, with markup in `.csxm` files, running in the browser on .NET WebAssembly.

This compiles `.csxm` files and `.module.css` files, and checks the rules of hooks as you build:

```csharp
Node Counter(string label, int start = 0) {
  var (count, setCount) = UseState(start);

  return (
    <button onClick={() => setCount(count + 1)}>
      {label}: {count}
    </button>
  );
}
```

The easiest start is a template: `dotnet new install Fibra.Templates`, then `dotnet new fibra -n MyApp`.

Without it, an app names this package as its SDK, with the version, as in `<Project Sdk="Fibra.Sdk/x.y.z">`. A component library uses `Microsoft.NET.Sdk` with a `PackageReference` to `Fibra.Sdk`.

[The guide](https://github.com/Hosch250/Fibra/blob/main/docs/guide.md) has the details.
