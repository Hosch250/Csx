# CSX

React-style components in C#. See [SPEC.md](SPEC.md) for the design.

The repo has phases 0 to 4 of the [plan](SPEC.md#12-phases), plus lazy loading and a test library: the compiler, the reconciler, React's hooks except [a few](#whats-missing), typed HTML, SVG and browser APIs, CSS modules, VS Code support, component libraries as NuGet packages, and templates for `dotnet new`.

## Run a sample

Requires the .NET 11 SDK. The `wasm-tools` workload isn't needed.

```
dotnet run --project samples/Counter
```

- `samples/Todo` is TodoMVC. Its statistics page is the `[Lazy]` component in `samples/TodoStats`, which is downloaded when it's first shown, or when its link gets the focus.
- `samples/TodoTests` has the tests of TodoMVC. Run them with `dotnet test samples/TodoTests`.
- `samples/Hooks` has a small demo of each hook.
- `samples/Lazy/App` shows lazy loading: a fallback while code downloads, preloading, and trying again after a failed download.
- `samples/Routes` has several pages, with links, a layout that some of them share, a search box that's kept in the address, and a page for unknown addresses.
- `samples/Events` shows every shape of event handler, and a form with functions as its actions.
- `samples/Guestbook` is a form that submits text and a photo to an ASP.NET Core server, which also serves the app. They share the message types. Start it with `dotnet run --project samples/Guestbook/Server` and open the address it prints.
- `samples/Notes` keeps its state in a context: a provider component downloads the notes, uploads new ones, and takes one back if the server refuses it. Start it with `dotnet run --project samples/Notes/Server`. Its tests, in `samples/Notes/Tests`, show how to stand in for a server: `dotnet test samples/Notes/Tests`.
- `samples/Packages` has a component library, `Acme.Ui`, and an app that gets it from a NuGet package, `Shop`. They use the CSX packages instead of this repo's projects, so they aren't in `Csx.slnx`. Pack first, and again after each change to CSX or `Acme.Ui`:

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

See [the spec](SPEC.md#512-styles-css-files-next-to-components) for global styles and the details.

## Pages and links

`Csx.Router` is a package of its own. Apps from the template have it; add it to others with `dotnet add package Csx.Router`. The address chooses the page, with a C# `switch`:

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
- `Routing.UseNavigation().To("/orders")` goes somewhere from code.
- `index.html` needs `<base href="/">`, or the app's folder, such as `<base href="/shop/">`. On your server, answer unknown addresses with `index.html`; in ASP.NET Core that's `app.MapFallbackToFile("index.html")`.

See [the spec](SPEC.md#513-routing-csxrouter) for the details.

## Test your components

`Csx.Testing` renders components without a browser, and finds elements as React Testing Library does. Tests are `.csxm` files in an xUnit, NUnit or MSTest project:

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

Tests that render something are `.csxm` files because they contain markup, which only the CSX compiler understands. Use `.cs` for the rest, such as [a stand-in for a server](samples/Notes/Tests/FakeServer.cs). A `.cs` file can render too, by calling the method that a tag compiles to, but that gets clumsy once there are children:

```csharp
var screen = Render(<TodoApp title="Todos"/>);            // .csxm
var screen = Render(TodoApp.Create(title: "Todos"));      // .cs
```

`dotnet test` runs both kinds. So does the Test Explorer of C# Dev Kit in VS Code, where clicking a test opens it in its `.csxm` file.

There's no layout, and CSS files aren't loaded, so an element that only a class hides counts as visible. See [the tests of the Notes sample](samples/Notes/Tests/NotesAppTests.csxm) for more examples, and [the spec](SPEC.md#10-testing-csxtesting) for the details.

## Languages

Numbers, dates and currencies are formatted for the browser's language. `Csx.Culture.Set("pl-PL")` switches to another one and renders everything again.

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

## Edit in VS Code

[editors/vscode](editors/vscode) is an extension for `.csxm` files, with completion, errors and quick fixes, navigation, rename, formatting and Emmet abbreviations. [Its readme](editors/vscode/README.md) has the details. To build it and install it (needs Node):

```
cd editors/vscode
npm ci
npm run package
code --install-extension csx-vscode-0.1.0.vsix
```

## Tests of CSX itself

```
dotnet test tests/Csx.Compiler.Tests
dotnet test tests/Csx.LanguageServer.Tests
dotnet test tests/Csx.Tests
dotnet test tests/Csx.Testing.Tests
dotnet test tests/Csx.Router.Tests
```

`npm test` in `editors/vscode` tests the extension in a VS Code window of its own, which it downloads. Set `VSCODE_PATH` to use an installed one. Run `npm run server` first.

The parser is tested against the cases in `tests/Csx.Compiler.Tests/Corpus`. After a deliberate change, run the tests with `CSX_UPDATE_CORPUS=1` and review the diff.

To see the C# that a `.csxm` file lowers to, build with `-p:EmitCompilerGeneratedFiles=true` and look in `obj/Debug/net11.0/generated`.

## Regenerate the HTML and browser APIs

The files in `src/Csx.Html/Generated` and `src/Csx.Browser/Generated` come from `@types/react` and TypeScript's `lib.dom.d.ts`. To rebuild them after changing `tools/catalog` or its pinned versions (needs Node):

```
cd tools/catalog
npm ci
npm run generate
```

## Use it in another project

`dotnet build samples/Packages/pack.proj` writes the CSX packages to `artifacts/packages`. Add that folder as a NuGet source, and install the templates from it:

```
dotnet nuget add source <full path of the repo>/artifacts/packages -n csx-local
dotnet new install artifacts/packages/Csx.Templates.0.1.0.nupkg
```

`dotnet new csx -n MyShop` then creates an app, and `dotnet new csx-lib -n Acme.Ui` a component library. Their `Directory.Build.rsp` makes `dotnet build` describe errors in terms of the markup. To get that in another project, copy it and the `.csx` folder from a new one. [The notes](src/Csx.Templates/NOTES.md) say how the templates work and what's left to do.

Without the templates:

- An app is `<Project Sdk="Csx.Sdk/0.1.0">`, like [Shop](samples/Packages/Shop/Shop.csproj).
- A library uses `Microsoft.NET.Sdk` with a `PackageReference` to `Csx.Sdk`, like [Acme.Ui](samples/Packages/Acme.Ui/Acme.Ui.csproj). `dotnet pack` makes a package that apps can add with `dotnet add package`.
- A test project uses `Microsoft.NET.Sdk` with a `PackageReference` to `Csx.Sdk`, `Csx.Testing` and your test framework.

## What's missing

- **Hooks:** `UseTransition` and `UseDeferredValue`, which need concurrent rendering, React 19's `UseActionState`, `UseFormStatus` and `UseOptimistic`, and the rarely needed `UseImperativeHandle`, `UseInsertionEffect`, `UseDebugValue` and `UseEffectEvent`.
- **Checks:** a `children` prop whose type is a delegate declared in the same project, instead of `Func` or `Action`, gets Roslyn's error for wrong content instead of CSX0311.
- **Styles:** `composes`, unique `@keyframes` names, and loading the CSS of `[Lazy]` components on demand. A relative `url(…)` hasn't been tested.
- **Contexts:** a context class in a `.cs` file can't be nested in another class.
- **Culture:** downloading a language's formats when the app switches to it. Until then, apps that switch need [a setting](#languages).
- **Testing:** a template for a test project, elements inside `dangerouslySetInnerHTML`, and dragging.
- **Routing:** asking before leaving a page with unsaved changes, and moving the focus for screen readers.
- **Editors:** `lorem` and shorthands such as `input:email` in Emmet abbreviations, renaming a CSS class, and showing the errors in `.module.css` files. In a `.cs` file, C# Dev Kit sees the components, but it doesn't find or rename their uses in `.csxm` files.

## Known build problem

If a build fails with "Source file … `.pdb` does not exist for framework asset materialization", build again. It's a bug in the .NET 11 WebAssembly SDK, triggered by building from `C:\…` in one terminal and `c:\…` in another. Setting `MSBUILDDISABLENODEREUSE=1` avoids it.
