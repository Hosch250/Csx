# Fibra.Dom

Part of [Fibra](https://github.com/Hosch250/Fibra): React-style components in C#, with markup in `.csxm` files, running in the browser on .NET WebAssembly.

This is the renderer. An app starts it in `Program.cs`:

```csharp
Fibra.Dom.CreateRoot("#app").Render(MyApp.App.Create());
```

You don't need to add this package yourself: apps that use `Fibra.Sdk` as their SDK get it.

[The guide](https://github.com/Hosch250/Fibra/blob/main/docs/guide.md) has the details.
