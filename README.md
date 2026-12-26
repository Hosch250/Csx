# Fibra

**React-style components in C#.** Write markup and C# in one file, keep state in hooks, and run it all in the browser on .NET WebAssembly. The syntax is called CSX: C# with JSX-like markup, in `.csxm` files.

```csharp
Node Counter(string label, int start = 0) {
  var (count, setCount) = UseState(start);

  return (
    <button onClick={() => setCount(count + 1)}>
      {label}: {count}
    </button>
  );
}

Node CounterPage() => (
  <main>
    <h1>Hello from C#</h1>
    <Counter label="Clicks"/>
    <Counter label="Points" start={10}/>
  </main>
);
```

A component is a function that returns markup, and its parameters are its props. If you know React, you already know most of CSX. If you know C#, everything between the tags is the language you use every day.

## Why Fibra?

- **One language for the whole app.** Share records, validation and business logic between your ASP.NET Core server and the browser. There's no API client to generate, and no second set of types to keep in step.
- **All of C#, not a subset.** LINQ, records, pattern matching and `async` work in components, and so do NuGet packages that run on WebAssembly.
- **The React model.** Function components, hooks, contexts, keys, refs, portals, error boundaries and lazy loading, with one-way data flow.
- **Mistakes show up in the build.** Props, HTML attributes and events are typed, and analyzers check the rules of hooks:

  ```
  Page.csxm(15,9): error CSX0201: <main> has no attribute 'clasName'. Did you mean 'className'?
  Page.csxm(18,6): error CS7036: <Counter> is missing the required prop 'label'.
  ```

## LINQ in your markup

A list with a search box:

```csharp
public record Product(int Id, string Name, decimal Price);

Node ProductList(IReadOnlyList<Product> products) {
  var (search, setSearch) = UseState("");
  var found = products.Where(p => p.Name.Contains(search, StringComparison.OrdinalIgnoreCase)).ToList();

  return (
    <section>
      <input placeholder="Search" value={search} onChange={e => setSearch(e.Target.Value)}/>
      <ul>
        {found.Select(p => <li key={p.Id}>{p.Name}: {p.Price.ToString("C")}</li>)}
      </ul>
      {found.Count == 0 ? <p>Nothing found.</p> : null}
    </section>
  );
}
```

## Tests without a browser

`Fibra.Testing` works like React Testing Library, in xUnit, NUnit or MSTest:

```csharp
[Fact]
public void CountsClicks() {
  var screen = Render(<Counter label="Clicks"/>);
  screen.GetByRole("button").Click();
  Assert.Equal("Clicks: 1", screen.GetByRole("button").Text);
}
```

## What comes with it

- **[Styles](docs/guide.md#styles):** CSS modules. `.is-open` in `Card.module.css` becomes the constant `CardStyles.IsOpen`.
- **[Routing](docs/guide.md#pages-and-links):** pages are a C# `switch` on the address.
- **Support in [VS Code](editors/vscode/README.md), [Visual Studio](editors/visualstudio/README.md) and [Rider](editors/rider/README.md):** completion, errors as you type, quick fixes, go to definition, rename and formatting.
- **[Component libraries](docs/guide.md#projects-and-packages):** ordinary NuGet packages. Add one, and use its tags.

## Try it

You need the [.NET 11 SDK](https://dotnet.microsoft.com/download). Run a sample, and open the address it prints:

```
git clone https://github.com/Hosch250/Fibra.git
cd Fibra
dotnet run --project samples/Counter
```

[The other samples](docs/guide.md#samples) each teach one thing, such as forms, pages and links, lazy loading, or an ASP.NET Core server.

### Start your own app

Fibra isn't on nuget.org yet, so build the packages and the templates from the repo first:

```
dotnet build samples/Packages/pack.proj
dotnet nuget add source <full path of the repo>/artifacts/packages -n fibra-local
dotnet new install artifacts/packages/Fibra.Templates.0.1.0.nupkg
```

Then, in a folder outside the repo:

```
dotnet new fibra -n MyApp
cd MyApp
dotnet run
```

The extensions for [VS Code](docs/guide.md#edit-in-vs-code), [Visual Studio](docs/guide.md#edit-in-visual-studio) and [Rider](docs/guide.md#edit-in-rider) are built from the repo too.

## Is it for you?

Fibra is version 0.1. It's ready to try and to build side projects with, but expect changes.

- **The first visit downloads .NET.** The app from the template is about 1.8 MB, compressed. That suits internal tools and apps that people keep open better than landing pages.
- **It only runs in the browser.** There's no server-side rendering, and no hot reload yet.
- **Compared to Blazor,** which also runs C# in the browser: Fibra has functions and hooks instead of component classes, lifecycle methods and Razor syntax. Blazor is mature and supported by Microsoft.
- **Compared to React with TypeScript:** you get C# and .NET, and give up the npm ecosystem and the smaller download. [A report](docs/guide.md#move-a-react-app) says what it would take to move an app.

[What's missing](docs/guide.md#whats-missing) has the full list.

## Learn more

- [The guide](docs/guide.md): samples, styles, routing, testing, languages and packages.
- [The spec](SPEC.md): how everything works, and why.
- [Contributing](CONTRIBUTING.md): how to test and change Fibra itself.

If you try it, [open an issue](https://github.com/Hosch250/Fibra/issues) and say what you'd need to use it for real.

Fibra has the [Apache 2.0 license](LICENSE).
