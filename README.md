# CSX

React-style components in C#. See [SPEC.md](SPEC.md) for the design.

The repo has phases 0 to 4 of the [plan](SPEC.md#12-phases), plus lazy loading, for the Dom target: the compiler, the reconciler, every hook except the concurrent ones, typed HTML, SVG and browser APIs, VS Code support, and component libraries as NuGet packages.

## Run a sample

Requires the .NET 11 SDK. The `wasm-tools` workload isn't needed.

```
dotnet run --project samples/Counter
```

- `samples/Todo` is TodoMVC. Its statistics page is the `[Lazy]` component in `samples/TodoStats`, which is downloaded when it's first shown, or when its link gets the focus.
- `samples/Hooks` has a small demo of each hook.
- `samples/Lazy/App` shows lazy loading: a fallback while code downloads, preloading, and trying again after a failed download.
- `samples/Events` shows every shape of event handler.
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

## Edit in VS Code

[editors/vscode](editors/vscode) is an extension for `.csxm` files, with completion, errors, navigation, rename and formatting. To build it and install it (needs Node):

```
cd editors/vscode
npm ci
npm run package
code --install-extension csx-vscode-0.1.0.vsix
```

## Tests

```
dotnet test tests/Csx.Compiler.Tests
dotnet test tests/Csx.LanguageServer.Tests
dotnet test tests/Csx.Tests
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

`dotnet build samples/Packages/pack.proj` writes the CSX packages to `artifacts/packages`. Add that folder as a NuGet source.

- An app is `<Project Sdk="Csx.Sdk/0.1.0">`, like [Shop](samples/Packages/Shop/Shop.csproj).
- A library uses `Microsoft.NET.Sdk` with a `PackageReference` to `Csx.Sdk`, like [Acme.Ui](samples/Packages/Acme.Ui/Acme.Ui.csproj). `dotnet pack` makes a package that apps can add with `dotnet add package`.

## What's missing

- **Targets:** only Dom. The React targets aren't started.
- **Hooks:** `UseTransition` and `UseDeferredValue`, which need concurrent rendering.
- **HTML:** functions as a form's `action`.
- **Checks:** name clashes (CSX0304), a wrong kind of render-prop child (CSX0311), an async effect without a token (CSX1004), a list element without a key (CSX1201; the renderer doesn't warn either), and the state rules (CSX1301 to CSX1303). An unknown attribute is an error, but in Roslyn's words instead of CSX0201's. The analyzers have no code fixes.
- **Styles:** `composes`, unique `@keyframes` names, and loading the CSS of `[Lazy]` components on demand. A relative `url(…)` hasn't been tested.
- **Contexts:** a context class in a `.cs` file can't be nested in another class.
- **Culture:** switching at runtime to a culture whose data the browser didn't download at startup hasn't been tested.
- **Editors:** code fixes other than adding a using directive, `lorem` and shorthands such as `input:email` in Emmet abbreviations, renaming a CSS class, and showing the errors in `.module.css` files. In a `.cs` file, C# Dev Kit sees the components, but it doesn't find or rename their uses in `.csxm` files.

## Known build problem

If a build fails with "Source file … `.pdb` does not exist for framework asset materialization", build again. It's a bug in the .NET 11 WebAssembly SDK, triggered by building from `C:\…` in one terminal and `c:\…` in another. Setting `MSBUILDDISABLENODEREUSE=1` avoids it.
