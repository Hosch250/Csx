# Fibra guide

The practical side of Fibra. [The readme](../README.md) introduces it, and [the spec](../SPEC.md) has the full design.

## Samples

Requires the .NET 11 SDK. The `wasm-tools` workload isn't needed.

```
dotnet run --project samples/Counter
```

Each sample teaches one thing. This is a good order to read them in:

| Project to run | Teaches |
|---|---|
| `samples/Counter` | a component with state |
| `samples/Events` | the shapes of an event handler |
| `samples/Forms` | functions as a form's actions |
| `samples/Hooks` | each hook, in a small demo |
| `samples/Browser` | listeners, elements, measuring and animation, and functions as a ref |
| `samples/Todo/App` | an app of several components, with a reducer, styles and [tests](../samples/Todo/Tests) |
| `samples/Routes` | pages, links, a shared layout, and state in the address |
| `samples/Lazy/App` | code that is downloaded when it's needed, and what to show until then |
| `samples/Notes/Server` | shared state in a context, and an ASP.NET Core server, with [tests](../samples/Notes/Tests) that stand in for it |
| `samples/Packages/Shop` | a component library, `Acme.Ui`, that an app gets from a NuGet package |

For `Notes`, open the address that the server prints. Run the tests with `dotnet test samples/Todo/Tests` and `dotnet test samples/Notes/Tests`.

`Packages` uses the Fibra packages instead of this repo's projects, so it isn't in `Fibra.slnx`. Pack first, and again after each change to Fibra or `Acme.Ui`:

```
dotnet build samples/Packages/pack.proj
dotnet run --project samples/Packages/Shop
```

Changes to a `.csxm` or `.css` file are picked up by the next build.

## Styles

Put `Card.module.css` next to `Card.csxm`, and its class names become constants: `.is-open` is `CardStyles.IsOpen`. The names in the bundle are unique, so components can't clash. `index.html` loads the styles of the app and its libraries with one link, named after the app's project:

```html
<link rel="stylesheet" href="TodoSample.styles.css">
```

See [the spec](../SPEC.md#512-styles-css-files-next-to-components) for global styles and the details.

## Pages and links

`Fibra.Router` is a package of its own. Apps from the template have it; add it to others with `dotnet add package Fibra.Router`. The address chooses the page, with a C# `switch`:

```csharp
Node App() => (
  <Router>
    <nav><Link to="/">Home</Link> <Link to="/orders">Orders</Link></nav>
    <CurrentPage/>
  </Router>
);

Node CurrentPage() => Routing.UseAddress().Segments switch {
  [] => <HomePage/>,
  ["orders"] => <OrdersPage/>,
  ["orders", var id] => <OrderPage id={id}/>,
  _ => <NotFoundPage/>
};
```

- **There's no `Outlet`.** The page appears where `<CurrentPage/>` is. For a layout that several pages share, write a component with `children`, such as `["orders"] => <OrdersLayout><OrdersPage/></OrdersLayout>`. It keeps its state while its pages change.
- `address.Query["page"]` reads `?page=2`, and `<Link to={address.WithQuery("page", "3")}>` changes it.
- `Routing.UseNavigation().To("/orders")` goes somewhere from code. For a page's own back button, `CanGoBack` says whether `Back()` stays in the app.
- `index.html` needs `<base href="/">`, or the app's folder, such as `<base href="/shop/">`. On your server, answer unknown addresses with `index.html`; in ASP.NET Core that's `app.MapFallbackToFile("index.html")`.

See [the spec](../SPEC.md#513-routing-fibrarouter) for the details.

## Load pages on demand

An app downloads all its code before it shows anything. To load part of it later, put that part in a library project, and mark the components that the app uses from it with `[Lazy]` and `public`:

```csharp
// Reports/ReportsPage.csxm
[Lazy]
public Node ReportsPage(int year) => <h1>Reports for {year}</h1>;

// in the app
<Suspense fallback={<p>Loading…</p>}><ReportsPage year={2026}/></Suspense>
```

In the app's own project, `[Lazy]` has no effect, and you get a warning, except with [an experimental setting](#experimental-let-publishing-split-the-app). The library's packages and styles load with it, unless the app uses them too. [samples/Lazy](../samples/Lazy) also shows what to do when the download fails, and how to start it early.

- **Start with the biggest part.** Publish the app and compare the sizes of the `.wasm.br` files in `wwwroot/_framework`. Small pages aren't worth a project.
- **Keep pages that share a lot of code in one project.** Otherwise, what they share needs another project.
- **Code that both sides use** goes in a third project, which both refer to. Its components must be `public`. The types of a lazy component's props belong there too.
- **An error stays when the page changes.** An `<ErrorBoundary>` around all the pages remains in place from one to the next, so a page that couldn't be loaded hides the one after it. Give the boundary a `key` for each page, or let its fallback call `reset` when the address changes.
- **Moving styles to another project changes their order.** A library's styles come before the app's, and those of a lazy library come last. If two rules set the same property on an element, keep them in the same project.

### Experimental: let publishing split the app

With this in the app's project file, `[Lazy]` also works on components in the app itself, without a library project:

```xml
<FibraExperimentalSplitting>true</FibraExperimentalSplitting>
```

Publishing then moves the code of each `[Lazy]` component, and the packages that only it needs, out of the first download. `dotnet run` doesn't split anything, so test the published app too.

It's experimental: it may change, and a new .NET SDK can break it. All the app's styles still load at the start, and so do all types in a `JsonSerializerContext` that the whole app uses. A library project can do better on both. It needs trimming, which is on by default, and doesn't work with AOT.

## Let the caller choose the element

A tag's name can't be a variable, as in `<Component>` with `as="section"` in React. But each tag is also a method, and a component can take that as a prop:

```csharp
public delegate Element Tag(Html.HtmlProps? props, params Node?[] children);

Node Panel(Tag tag, string? className = null, Children children = default) =>
  tag(new() { className = $"glass {className}" }, <>{children}</>);

Node Page() => <Panel tag={Html.section}>Hello</Panel>;
```

This fits tags that have only the common attributes, such as `section`, `aside` and `article`. Others, such as `div` and `h2`, have a props type of their own, so `Html.div` is a compile error here. For those, choose with a `switch`:

```csharp
Node Heading(int level, Children children) => level switch {
  1 => <h1>{children}</h1>,
  2 => <h2>{children}</h2>,
  _ => <h3>{children}</h3>
};
```

## Test your components

`Fibra.Testing` renders components without a browser, and finds elements as React Testing Library does. Tests are `.csxm` files in an xUnit, NUnit or MSTest project:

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

- **Find elements** by role, label, text, placeholder, value, alt text, title or test id. `GetBy…` throws when there isn't exactly one, `QueryBy…` returns null when there's none, and `await screen.FindBy…` waits for it.
- **Use them** with `Click`, `Type`, `Clear`, `Press`, `Select`, `Upload`, `Hover` and more.
- **Prepare the page** by creating it first: `var screen = new TestScreen();`, then for example `Window.LocalStorage.SetItem(…)`, then `screen.Render(<App/>)`.
- **To use a test project with an app,** reference the app's project, and add `<InternalsVisibleTo Include="MyApp.Tests" />` to that one, because components are internal unless they say `public`.

Tests that render something are `.csxm` files because they contain markup, which only the CSX compiler understands. Use `.cs` for the rest, such as [a stand-in for a server](../samples/Notes/Tests/FakeServer.cs). A `.cs` file can render too, by calling the method that a tag compiles to, but that gets clumsy once there are children:

```csharp
var screen = Render(<Greeting name="Ann"/>);            // .csxm
var screen = Render(Greeting.Create(name: "Ann"));      // .cs
```

`dotnet test` runs both kinds. So does the Test Explorer of C# Dev Kit in VS Code, where clicking a test opens it in its `.csxm` file.

There's no layout, and CSS files aren't loaded, so an element that only a class hides counts as visible. See [the tests of the Notes sample](../samples/Notes/Tests/NotesAppTests.csxm) for more examples, and [the spec](../SPEC.md#10-testing-fibratesting) for the details.

## Languages

Numbers, dates and currencies are formatted for the browser's language. `Fibra.Culture.Set("pl-PL")` switches to another one and renders everything again.

**If your app lets people switch languages, add this to its project file:**

```xml
<PropertyGroup>
  <BlazorWebAssemblyLoadAllGlobalizationData>true</BlazorWebAssemblyLoadAllGlobalizationData>
</PropertyGroup>
```

Without it, .NET downloads only one file of formats, chosen by the browser's language at startup:

| Browser's language | Languages with the right formats |
|---|---|
| English, or French, Italian, German or Spanish as spoken in the main country (`fr`, `fr-FR`) | English, French, Italian, German, Spanish |
| Chinese, Japanese, Korean | English, Chinese, Japanese, Korean |
| any other | about 45 languages: all that .NET has for the browser, except Chinese, Japanese and Korean |

Switching to a language outside that file gives no error, but the formats stay those of another language: `PLN9.50` instead of `9,50 zł`. With the setting, all of these languages work at once, about 50 in total, and the download is 1.6 MB instead of 0.6 to 1.2 MB, before compression.

## Projects and packages

`dotnet build samples/Packages/pack.proj` writes the Fibra packages to `artifacts/packages`. Add that folder as a NuGet source, and install the templates from it:

```
dotnet nuget add source <full path of the repo>/artifacts/packages -n fibra-local
dotnet new install artifacts/packages/Fibra.Templates.0.1.0.nupkg
```

`dotnet new fibra -n MyShop` then creates an app, and `dotnet new fibra-lib -n Acme.Ui` a component library. Their `Directory.Build.rsp` makes `dotnet build` describe errors in terms of the markup. To get that in another project, copy it and the `.fibra` folder from a new one. [The notes](../src/Fibra.Templates/NOTES.md) say how the templates work and what's left to do.

Without the templates:

- An app is `<Project Sdk="Fibra.Sdk/0.1.0">`, like [Shop](../samples/Packages/Shop/Shop.csproj).
- A library uses `Microsoft.NET.Sdk` with a `PackageReference` to `Fibra.Sdk`, like [Acme.Ui](../samples/Packages/Acme.Ui/Acme.Ui.csproj). `dotnet pack` makes a package that apps can add with `dotnet add package`.
- A test project uses `Microsoft.NET.Sdk` with a `PackageReference` to `Fibra.Sdk`, `Fibra.Testing` and your test framework.

## Move a React app

There's no automatic converter: types, npm packages and small differences between JavaScript and C# need decisions. A report says what an app uses, and what has no counterpart in Fibra. It needs Node 21 or newer, and only reads files:

```
node .claude/skills/migrate-from-react/scripts/report.mjs <folder with package.json>
```

[The skill](../.claude/skills/migrate-from-react/SKILL.md) next to it describes the whole way, for people and for Claude. To use it with Claude Code in your app's folder, copy `migrate-from-react` and `fibra` from `.claude/skills` into the `.claude/skills` folder there, and ask Claude to move the app to Fibra.

## Edit in VS Code

[editors/vscode](../editors/vscode) is an extension for `.csxm` files, with completion, errors and quick fixes, navigation, rename, formatting and Emmet abbreviations. [Its readme](../editors/vscode/README.md) has the details. To build it and install it (needs Node):

```
cd editors/vscode
npm ci
npm run package
code --install-extension fibra-vscode-0.1.0.vsix
```

## Edit in Visual Studio

[editors/visualstudio](../editors/visualstudio) has the same features for Visual Studio 2026. Build it, close Visual Studio, and open `Fibra.VisualStudio.vsix` in `editors/visualstudio/bin/Release/vs18_11` to install it:

```
dotnet build editors/visualstudio -c Release
```

## Edit in Rider

[editors/rider](../editors/rider) is a plugin with the same features. [Its readme](../editors/rider/README.md) says how to build and install it (needs a JDK).

## What's missing

- **Lazy loading:** splitting the app's own project is [experimental](#experimental-let-publishing-split-the-app), and doesn't split its styles.
- **Checks:** a `children` prop whose type is a delegate declared in the same project, instead of `Func` or `Action`, gets Roslyn's error for wrong content instead of CSX0311.
- **Styles:** `composes` and unique `@keyframes` names. A relative `url(…)` hasn't been tested.
- **Culture:** downloading a language's formats when the app switches to it. Until then, apps that switch need [a setting](#languages).
- **Testing:** a template for a test project, elements inside `dangerouslySetInnerHTML`, and dragging.
- **Routing:** asking before leaving a page with unsaved changes, and moving the focus for screen readers.
- **Editors:** `lorem` and shorthands such as `input:email` in Emmet abbreviations, renaming a CSS class, and showing the errors in `.module.css` files. In a `.cs` file, Visual Studio and C# Dev Kit see the components, but they don't find or rename their uses in `.csxm` files.

## Known build problem

If a build fails with "Source file … `.pdb` does not exist for framework asset materialization", build again. It's a bug in the .NET 11 WebAssembly SDK, triggered by building from `C:\…` in one terminal and `c:\…` in another. Setting `MSBUILDDISABLENODEREUSE=1` avoids it.
