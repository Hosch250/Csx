# Fibra

React-style components in C#: a compiler for `.csxm` files, a renderer for the browser (.NET WebAssembly), and tools around them. `SPEC.md` is the design. `README.md` introduces Fibra to new users, and `docs/guide.md` is for those who use it. The spec is long, so search for the section you need. **Fibra** is the project; **CSX** is the syntax, so `.csxm` and the `CSX1234` codes keep that name.

To write or change `.csxm` files, use the `fibra` skill in `.claude/skills/fibra`. `.claude/skills/migrate-from-react` is for moving React apps to Fibra. Keep both up to date when features change.

## Where things are

| Folder | |
|---|---|
| `src/Fibra.Compiler` | parser and lowering from `.csxm` to C#. `ExpressionTracker` decides where markup can start. `ErrorWording` rewords compiler errors |
| `src/Fibra.Generator` | the source generator, which runs the compiler |
| `src/Fibra.Analyzers`, `src/Fibra.CodeFixes` | rules on the lowered C# (CSX1xxx), and their fixes |
| `src/Fibra.Core` | `Node`, `Element`, hooks, contexts. Doesn't know about the browser |
| `src/Fibra.Html`, `src/Fibra.Browser` | typed HTML and browser APIs. `Generated/` comes from `tools/catalog`: never edit it by hand |
| `src/Fibra.Dom` | the renderer: reconciler, commits, events. `wwwroot/` has its JavaScript side |
| `src/Fibra.Router` | pages and links. Only uses the public API of the others, and not the renderer |
| `src/Fibra.Testing` | renders into a page in memory, for tests of components |
| `src/Fibra.Sdk`, `src/Fibra.Build` | MSBuild targets and tasks |
| `src/Fibra.Logger`, `src/Fibra.Templates` | the error wording for `dotnet build`, and `dotnet new` templates. Read `NOTES.md` in `Fibra.Templates` before changing either |
| `src/Fibra.LanguageServer`, `editors/vscode`, `editors/visualstudio`, `editors/rider` | the editor support. The other two use the grammar in `editors/vscode` too |

Samples and tests get the SDK from source, through `src/Fibra.Sdk/FromSource.targets`.

## Build and test

Needs the .NET 11 SDK. Set `MSBUILDDISABLENODEREUSE=1`, and build with:

```
dotnet build Fibra.slnx -p:UseSharedCompilation=false
```

Without `UseSharedCompilation=false`, the compiler server can keep running an old build of the generator and analyzers, so a change seems to do nothing.

```
dotnet test tests/Fibra.Compiler.Tests         # parser, lowering, analyzers
dotnet test tests/Fibra.LanguageServer.Tests   # editor features and code fixes
dotnet test tests/Fibra.Tests                  # renderer, hooks, build targets
dotnet test tests/Fibra.Testing.Tests          # the test library
dotnet test tests/Fibra.Router.Tests           # the router
dotnet test samples/Todo/Tests
dotnet test samples/Notes/Tests
```

After one build, run these at the same time with `--no-build`. Don't run several builds at once: they write the same files.

- **Parser:** the cases are in `tests/Fibra.Compiler.Tests/Corpus`. After a deliberate change, run with `FIBRA_UPDATE_CORPUS=1`, review the diff, and build again.
- **Lowered code:** build with `-p:EmitCompilerGeneratedFiles=true` and look in `obj/Debug/net11.0/generated`.
- **VS Code extension:** in `editors/vscode`, run `npm run server`, then `npm test`. `VSCODE_PATH` uses an installed VS Code instead of downloading one, and `FIBRA_TEST_FILTER` picks tests by name. The tests open a window.
- **Visual Studio extension:** not in `Fibra.slnx`. Run `dotnet build editors/visualstudio -c Release`. It uses the grammar and `language-configuration.json` of `editors/vscode`. It has no tests of its own: try it in a separate instance, as its readme says.
- **Rider plugin:** in `editors/rider`, run `./gradlew testInRider`. It needs a JDK 25 and opens a Rider window. `RIDER_PATH` uses an installed Rider instead of downloading one, and `FIBRA_TEST_FILTER` works here too. Rider asks for a license the first time, which a person has to do.
- **Packages:** `samples/Packages` uses the NuGet packages. Run `dotnet build samples/Packages/pack.proj` after each change to Fibra.
- **In the browser:** the tests don't cover `src/Fibra.Dom/wwwroot`. After changing it, or anything about publishing, run a sample. Publishing trims the app, so it can behave differently from `dotnet run`. After changing a feature switch, delete the app's `obj` first, or the old trimmed files are used.

## Rules that are easy to break

- Warnings are errors.
- The compiler, generator, analyzers, code fixes, build tasks and logger target `netstandard2.0`, because they run inside other tools. The first four use Roslyn 5.3; don't raise it, or older SDKs and editors can't load them. The language server and the tests use newer versions.
- `Fibra.Analyzers` can't use Roslyn's Workspaces. That's why the code fixes are a project of their own.
- An analyzer must report inside the node it's registered for. Otherwise the editor, which analyzes one file at a time, drops the diagnostic.
- The parser must recover from half-typed markup and still produce C#, or completion stops working while people type.
- Trimming breaks reflection, so code that runs in the browser doesn't use it.
- A new place where markup can start needs a change in `ExpressionTracker`, in the TextMate grammar in `editors/vscode/syntaxes`, and in the spec (3.1).
- A new diagnostic needs a code from the ranges in the spec (9.5) and a test, and often a code fix.
- The `.csxm` files in `samples` must be formatted: a language server test checks them.

## Style

- Keep files small and about one thing, and functions short. Look over both after writing code.
- Always remove unused `using` lines after writing code. The build doesn't report them, but this removes them: `dotnet format style Fibra.slnx --diagnostics IDE0005 --severity info`.
- Comments and docs are plain, short sentences that say why. Behavior that users see belongs in `SPEC.md`, and in `docs/guide.md` if they need it in their apps. Remove what you build from "What's missing" there. Keep `README.md` short, and its examples working.
