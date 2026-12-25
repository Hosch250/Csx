# Fibra.Templates: notes and next steps

The package has two templates. It exists only locally: nothing has been published to nuget.org.

| Command | Creates |
|---|---|
| `dotnet new fibra -n MyShop` | a browser app with two pages, and a component with its styles |
| `dotnet new fibra-lib -n Acme.Ui` | a component library, ready for `dotnet pack` |

## Try them

From the root of the repo:

```
dotnet build samples/Packages/pack.proj
dotnet nuget add source <full path of the repo>/artifacts/packages -n fibra-local
dotnet new install artifacts/packages/Fibra.Templates.0.1.0.nupkg
```

The source is needed because the new projects get the Fibra packages from NuGet. To undo it all: `dotnet new uninstall Fibra.Templates` and `dotnet nuget remove source fibra-local`.

NuGet keeps the first copy of a version that it unpacks. After changing Fibra without a new version, delete the `fibra.*` folders in `~/.nuget/packages`, or new projects keep using the old build. After changing a template, install it again with `--force`.

## How they work

- **Project files are named `.csproj.in`.** Packing writes the `.csproj` files, with `FIBRA_VERSION` replaced by the version in `Fibra.Version.props`. So install the package, not this folder.
- **The dash in `FibraApp-1` and `FibraLibrary-1` matters.** `dotnet new` replaces that name in several forms, such as the name itself and the name as an identifier. Without the dash the forms look the same, and an app called `My App` linked to `My_App.styles.css`, which doesn't exist.
- **`FIBRA_NAMESPACE`** becomes the project's name as a namespace: `my-app` gives `my_app`.
- **`Program.cs` uses the full name, `MyShop.App`,** so that a project called `App` compiles too.

## The logger

`dotnet build` says "`<Card>` is missing the required prop 'title'." instead of the C# compiler's "There is no argument given that corresponds to…" (spec 9.4). Each new project has two files for it, which belong in source control:

- `Directory.Build.rsp` turns off MSBuild's console logger and turns on ours. MSBuild only reads the one closest to the project or solution that is built. For a solution in a parent folder, move both there.
- `.fibra/Fibra.Logger.dll` is a copy, not a package, because MSBuild loads loggers before it restores packages. Without the DLL, every build stops with MSB1021.

The DLL changes nothing but the errors in `.csxm` files. The wording is in `ErrorWording` in `Fibra.Compiler`, which the language server uses too, so updating `Fibra.Sdk` updates the wording in both. If anything goes wrong there, the compiler's own message appears.

- **Keep `ErrorWording.ForBuild` and the message `FIBRACOMPILER` in `Fibra.Sdk.targets` as they are.** Projects have old copies of the DLL that depend on them.
- **On the command line, "A setter takes the new value" only appears for a setter that is a prop of the component.** The editor knows types, so it also recognizes other setters.
- **Not tested:** `MSBuild.exe` and builds in Visual Studio.

## Next steps

1. **An automated test.** The templates were checked by hand: created, built, and run in a browser. A test should pack them, create a project with an awkward name such as `My App`, and build it.
2. **Before publishing, when you decide to:**
   - check that the `Fibra.*` package names are free on nuget.org;
   - add a readme and an icon to the packages;
   - publish the other `Fibra.*` packages first, or at the same time, because new projects need them.
3. **Maybe later:** an item template for a component with its `.module.css`, and a solution template with an app, a library and tests.
