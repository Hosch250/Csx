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
- `samples/Events` shows every shape of event handler, and a form with functions as its actions.
- `samples/Guestbook` is a form that submits text and a photo to an ASP.NET Core server, which also serves the app. They share the message types. Start it with `dotnet run --project samples/Guestbook/Server` and open the address it prints.
- `samples/Notes` keeps its state in a context: a provider component downloads the notes, uploads new ones, and takes one back if the server refuses it. Start it with `dotnet run --project samples/Notes/Server`.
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

`dotnet build samples/Packages/pack.proj` writes the CSX packages to `artifacts/packages`. Add that folder as a NuGet source, and install the templates from it:

```
dotnet nuget add source <full path of the repo>/artifacts/packages -n csx-local
dotnet new install artifacts/packages/Csx.Templates.0.1.0.nupkg
```

`dotnet new csx -n MyShop` then creates an app, and `dotnet new csx-lib -n Acme.Ui` a component library. Their `Directory.Build.rsp` makes `dotnet build` describe errors in terms of the markup. To get that in another project, copy it and the `.csx` folder from a new one. [The notes](src/Csx.Templates/NOTES.md) say how the templates work and what's left to do.

Without the templates:

- An app is `<Project Sdk="Csx.Sdk/0.1.0">`, like [Shop](samples/Packages/Shop/Shop.csproj).
- A library uses `Microsoft.NET.Sdk` with a `PackageReference` to `Csx.Sdk`, like [Acme.Ui](samples/Packages/Acme.Ui/Acme.Ui.csproj). `dotnet pack` makes a package that apps can add with `dotnet add package`.

## What's missing

- **Targets:** only Dom. The React targets aren't started.
- **Hooks:** `UseTransition` and `UseDeferredValue`, which need concurrent rendering, and `UseActionState`, `UseFormStatus` and `UseOptimistic`.
- **Checks:** the renderer doesn't warn about missing keys, so only lists that the analyzer recognizes (CSX1201) are checked. A `children` prop whose type is a delegate declared in the same project, instead of `Func` or `Action`, gets Roslyn's error for wrong content instead of CSX0311.
- **Styles:** `composes`, unique `@keyframes` names, and loading the CSS of `[Lazy]` components on demand. A relative `url(…)` hasn't been tested.
- **Contexts:** a context class in a `.cs` file can't be nested in another class.
- **Culture:** downloading a language's formats when the app switches to it. Until then, apps that switch need [a setting](#languages).
- **Editors:** `lorem` and shorthands such as `input:email` in Emmet abbreviations, renaming a CSS class, and showing the errors in `.module.css` files. In a `.cs` file, C# Dev Kit sees the components, but it doesn't find or rename their uses in `.csxm` files.

## Known build problem

If a build fails with "Source file … `.pdb` does not exist for framework asset materialization", build again. It's a bug in the .NET 11 WebAssembly SDK, triggered by building from `C:\…` in one terminal and `c:\…` in another. Setting `MSBUILDDISABLENODEREUSE=1` avoids it.
