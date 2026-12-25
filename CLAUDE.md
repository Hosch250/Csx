# CSX

React-style components in C#: a compiler for `.csxm` files, a renderer for the browser (.NET WebAssembly), and tools around them. `SPEC.md` is the design. `README.md` introduces CSX to new users, and `docs/guide.md` is for those who use it. The spec is long, so search for the section you need.

To write or change `.csxm` files, use the `csx` skill in `.claude/skills/csx`.

## Where things are

| Folder | |
|---|---|
| `src/Csx.Compiler` | parser and lowering from `.csxm` to C#. `ExpressionTracker` decides where markup can start. `ErrorWording` rewords compiler errors |
| `src/Csx.Generator` | the source generator, which runs the compiler |
| `src/Csx.Analyzers`, `src/Csx.CodeFixes` | rules on the lowered C# (CSX1xxx), and their fixes |
| `src/Csx.Core` | `Node`, `Element`, hooks, contexts. Doesn't know about the browser |
| `src/Csx.Html`, `src/Csx.Browser` | typed HTML and browser APIs. `Generated/` comes from `tools/catalog`: never edit it by hand |
| `src/Csx.Dom` | the renderer: reconciler, commits, events. `wwwroot/` has its JavaScript side |
| `src/Csx.Router` | pages and links. Only uses the public API of the others, and not the renderer |
| `src/Csx.Testing` | renders into a page in memory, for tests of components |
| `src/Csx.Sdk`, `src/Csx.Build` | MSBuild targets and tasks |
| `src/Csx.Logger`, `src/Csx.Templates` | the error wording for `dotnet build`, and `dotnet new` templates. Read `NOTES.md` in `Csx.Templates` before changing either |
| `src/Csx.LanguageServer`, `editors/vscode` | the editor support |

Samples and tests get the SDK from source, through `src/Csx.Sdk/FromSource.targets`.

## Build and test

Needs the .NET 11 SDK. Set `MSBUILDDISABLENODEREUSE=1`, and build with:

```
dotnet build Csx.slnx -p:UseSharedCompilation=false
```

Without `UseSharedCompilation=false`, the compiler server can keep running an old build of the generator and analyzers, so a change seems to do nothing.

```
dotnet test tests/Csx.Compiler.Tests         # parser, lowering, analyzers
dotnet test tests/Csx.LanguageServer.Tests   # editor features and code fixes
dotnet test tests/Csx.Tests                  # renderer, hooks, build targets
dotnet test tests/Csx.Testing.Tests          # the test library
dotnet test tests/Csx.Router.Tests           # the router
dotnet test samples/Todo/Tests
dotnet test samples/Notes/Tests
```

After one build, run these at the same time with `--no-build`. Don't run several builds at once: they write the same files.

- **Parser:** the cases are in `tests/Csx.Compiler.Tests/Corpus`. After a deliberate change, run with `CSX_UPDATE_CORPUS=1`, review the diff, and build again.
- **Lowered code:** build with `-p:EmitCompilerGeneratedFiles=true` and look in `obj/Debug/net11.0/generated`.
- **VS Code extension:** in `editors/vscode`, run `npm run server`, then `npm test`. `VSCODE_PATH` uses an installed VS Code instead of downloading one, and `CSX_TEST_FILTER` picks tests by name. The tests open a window.
- **Packages:** `samples/Packages` uses the NuGet packages. Run `dotnet build samples/Packages/pack.proj` after each change to CSX.
- **In the browser:** the tests don't cover `src/Csx.Dom/wwwroot`. After changing it, or anything about publishing, run a sample. Publishing trims the app, so it can behave differently from `dotnet run`. After changing a feature switch, delete the app's `obj` first, or the old trimmed files are used.

## Rules that are easy to break

- Warnings are errors.
- The compiler, generator, analyzers, code fixes, build tasks and logger target `netstandard2.0`, because they run inside other tools. The first four use Roslyn 5.3; don't raise it, or older SDKs and editors can't load them. The language server and the tests use newer versions.
- `Csx.Analyzers` can't use Roslyn's Workspaces. That's why the code fixes are a project of their own.
- An analyzer must report inside the node it's registered for. Otherwise the editor, which analyzes one file at a time, drops the diagnostic.
- The parser must recover from half-typed markup and still produce C#, or completion stops working while people type.
- Trimming breaks reflection, so code that runs in the browser doesn't use it.
- A new place where markup can start needs a change in `ExpressionTracker`, in the TextMate grammar in `editors/vscode/syntaxes`, and in the spec (3.1).
- A new diagnostic needs a code from the ranges in the spec (9.5) and a test, and often a code fix.
- The `.csxm` files in `samples` must be formatted: a language server test checks them.

## Style

- Keep files small and about one thing, and functions short. Look over both after writing code.
- Comments and docs are plain, short sentences that say why. Behavior that users see belongs in `SPEC.md`, and in `docs/guide.md` if they need it in their apps. Remove what you build from "What's missing" there. Keep `README.md` short, and its examples working.
