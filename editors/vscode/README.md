# CSX for VS Code

Support for `.csxm` files: [CSX](https://github.com/Hosch250/Csx), React-style components in C#.

- Completion of tags, props, HTML attributes and C#. It adds the using directive that a component or type needs, and there's a quick fix for one that's missing
- Emmet abbreviations: `ul.list>li*3` expands to CSX, with constants for the classes in the component's CSS file
- The errors and warnings of a build, as you type, with quick fixes for many: a missing key or dependency, a misspelled attribute, state that is out of date, and others
- Hover, go to definition, find references and rename, across files and projects. Go to definition also opens the source of packages
- Formatting of the file or the selection. It keeps your line breaks, and follows the C# settings in `.editorconfig`
- Close tags added as you type, and both tags of an element edited together

It needs the .NET 11 SDK. Run `dotnet restore` or build the project once, so that its packages are there. Files are only checked when they belong to a project below the folder that's open.

If something seems out of date, run the command **CSX: Restart Language Server**. The language server writes to the **CSX** channel in the Output panel.

## Settings

| Setting | |
|---|---|
| `csx.dotnetPath` | The `dotnet` command that runs the language server |
| `csx.serverPath` | A `Csx.LanguageServer.dll` to use instead of the one in the extension |
| `csx.autoCloseTags` | Whether typing `>` adds the close tag |
| `csx.trace.server` | Logs the messages between VS Code and the server |
