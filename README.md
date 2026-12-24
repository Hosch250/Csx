# CSX

React-style components in C#. See [SPEC.md](SPEC.md) for the design.

The repo is at phase 0, the spike: `Counter.csxm` is lowered to C# by hand and runs in the browser on the Dom target.

## Run the counter

Requires the .NET 11 SDK. The `wasm-tools` workload isn't needed.

```
dotnet run --project samples/Counter
```

`samples/Events` shows every shape of event handler.

After changing `Counter.csxm`, lower it again. A test fails if the checked-in `Counter.g.cs` is out of date.

```
dotnet run --project src/Csx.Compiler -- samples/Counter/Counter.csxm samples/Counter/Counter.g.cs CounterSample
dotnet test Csx.slnx
```

## What the spike leaves out

- **Compiler:** component parameters and children, fragments, spreads, `data-*`/`aria-*` attributes, type arguments on tags, markup in initializers, the `setX(x => …)` short form (write `setX.Update(x => …)`), `#line` maps, and error recovery. Most of the missing markup syntax is reported as an error.
- **Dom:** diffing. Every update replaces the whole DOM under the root, so focus, selection and scroll position are lost.
- **Hooks and HTML:** only `UseState`, mouse and keyboard events (without `preventDefault` or `stopPropagation`), and a few elements and attributes.

## Known build problem

If a build fails with "Source file … `.pdb` does not exist for framework asset materialization", build again. It's a bug in the .NET 11 WebAssembly SDK, triggered by building from `C:\…` in one terminal and `c:\…` in another. Setting `MSBUILDDISABLENODEREUSE=1` avoids it.
