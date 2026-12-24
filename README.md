# CSX

React-style components in C#. See [SPEC.md](SPEC.md) for the design.

The repo has phases 0 and 1 of the [plan](SPEC.md#12-phases): the compiler works, and the Dom renderer is still the simple one from the spike.

## Run a sample

Requires the .NET 11 SDK. The `wasm-tools` workload isn't needed.

```
dotnet run --project samples/Counter
```

`samples/Todo` passes props through several components. `samples/Events` shows every shape of event handler. Changes to a `.csxm` file are picked up by the next build.

## Tests

```
dotnet test tests/Csx.Compiler.Tests
dotnet test tests/Csx.Tests
```

The parser is tested against the cases in `tests/Csx.Compiler.Tests/Corpus`. After a deliberate change, run the tests with `CSX_UPDATE_CORPUS=1` and review the diff.

To see the C# that a `.csxm` file lowers to, build with `-p:EmitCompilerGeneratedFiles=true` and look in `obj/Debug/net11.0/generated`.

## Use it in another project

Pack `Csx.Core`, `Csx.Html`, `Csx.Dom` and `Csx.Sdk` with `dotnet pack src/<name> -o <feed folder>`, and add that folder as a NuGet source. An app is `<Project Sdk="Csx.Sdk/0.1.0">`. A library uses `Microsoft.NET.Sdk` with a `PackageReference` to `Csx.Sdk`.

## What's missing

- **Dom:** diffing. Every update replaces the whole DOM under the root, so focus, selection and scroll position are lost.
- **Hooks and HTML:** only `UseState`, mouse and keyboard events (without `preventDefault` or `stopPropagation`), and a few elements and attributes.
- **Compiler checks:** missing effect dependencies (CSX1003), name clashes (CSX0304), and a wrong kind of render-prop child (CSX0311).
- **Editors:** there's no language server yet, and design-time builds emit signatures only, so an editor doesn't show errors in `.csxm` files. `dotnet build` does.

## Known build problem

If a build fails with "Source file … `.pdb` does not exist for framework asset materialization", build again. It's a bug in the .NET 11 WebAssembly SDK, triggered by building from `C:\…` in one terminal and `c:\…` in another. Setting `MSBUILDDISABLENODEREUSE=1` avoids it.
