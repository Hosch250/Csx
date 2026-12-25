# Fibra for Rider

Support for `.csxm` files: [Fibra](https://github.com/Hosch250/Fibra), React-style components in C#. It uses the same language server and colors as [the VS Code extension](../vscode/README.md), so the features are the same:

- Completion of tags, props, HTML attributes and C#, with the using directives they need, and Emmet abbreviations
- The errors and warnings of a build, as you type, with quick fixes
- Hover, go to definition, find usages and rename, across `.csxm` files and projects
- Formatting of the file or the selection. A file keeps the indentation it has, or gets the one from a section for `.csxm` files in `.editorconfig`
- Close tags added as you type, and both tags of an element edited together

Rider itself keeps handling `.cs` files. Find usages and rename that start there don't reach the `.csxm` files.

It needs Rider 2026.2 or later and the .NET 11 SDK. Build the project once, so that its packages are there.

## Build and install

This needs a JDK, version 25. It downloads Rider, unless `RIDER_PATH` is the folder of an installed one, such as `C:\Program Files\JetBrains\JetBrains Rider 2026.3.2`.

```
cd editors/rider
./gradlew buildPlugin
```

Then, in Rider: Settings > Plugins > ⚙ > Install Plugin from Disk, and choose the file in `build/distributions`.

## Settings

Under Settings > Languages & Frameworks > Fibra: the `dotnet` command that runs the language server, a `Fibra.LanguageServer.dll` to use instead of the one in the plugin, and whether typing `>` adds the close tag. The language server's state is in the status bar, where it can be restarted.

## Test

`./gradlew testInRider` starts Rider with settings of its own, opens this repo in it, and runs the checks in `src/ideTest`. Rider asks for a license the first time. Leave its window in front: suggestions close when it loses the focus. `FIBRA_TEST_FILTER` picks tests by name.
