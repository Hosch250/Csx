# Contributing to CSX

The repo has phases 0 to 4 of the [plan](SPEC.md#12-phases). [The guide](docs/guide.md) lists [what's missing](docs/guide.md#whats-missing).

## Tests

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
