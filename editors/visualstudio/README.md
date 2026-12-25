# Fibra for Visual Studio

Support for `.csxm` files: [Fibra](https://github.com/Hosch250/Fibra), React-style components in C#.

It has the features of [the extension for VS Code](../vscode/README.md), from the same language server: completion with Emmet abbreviations, errors in the Error List as you type, quick fixes, hover, go to definition, find references, rename, formatting, and tags that are closed and edited together.

It needs Visual Studio 2026 (18.11 or newer) and the .NET 11 SDK. Build the solution once, so that its packages are there.

A file is indented the way it already is, or as `.editorconfig` says. A new file gets two spaces.

The messages between Visual Studio and the server are logged in `%TEMP%\VSLogs`, in the files with `FibraLanguageClient` in their name.

## Build it

```
dotnet build editors/visualstudio -c Release
```

Close Visual Studio, and open `editors/visualstudio/bin/Release/vs18_11/Fibra.VisualStudio.vsix` to install it.

## Try a change

Use an instance of Visual Studio that is apart from your own. In a developer command prompt:

```
VSIXInstaller /quiet /rootSuffix:Fibra Fibra.VisualStudio.vsix
devenv /rootSuffix Fibra /updateConfiguration
devenv /rootSuffix Fibra
```

The second command is needed after each install, because the installer doesn't tell a separate instance that something changed. The installer refuses an older version than the one that's there.
