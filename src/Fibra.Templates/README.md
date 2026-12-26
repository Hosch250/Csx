# Fibra.Templates

Part of [Fibra](https://github.com/Hosch250/Fibra): React-style components in C#, with markup in `.csxm` files, running in the browser on .NET WebAssembly.

These are the templates for new projects. You need the .NET 11 SDK:

```
dotnet new install Fibra.Templates
dotnet new fibra -n MyApp
cd MyApp
dotnet run
```

| Command | Creates |
|---|---|
| `dotnet new fibra -n MyApp` | a browser app with two pages, and a component with its styles |
| `dotnet new fibra-lib -n Acme.Ui` | a component library, ready for `dotnet pack` |

[The guide](https://github.com/Hosch250/Fibra/blob/main/docs/guide.md) has the details.
