import * as vscode from "vscode";
import { LanguageClient, type LanguageClientOptions, type ServerOptions } from "vscode-languageclient/node";
import { registerTagClosing } from "./tagClosing";

let client: LanguageClient | undefined;

export async function activate(context: vscode.ExtensionContext): Promise<void> {
  context.subscriptions.push(vscode.commands.registerCommand("fibra.restartServer", () => client?.restart()));

  client = new LanguageClient("fibra", "Fibra", serverOptions(context), clientOptions(context));
  context.subscriptions.push(registerTagClosing(client));
  await client.start();
}

export function deactivate(): Promise<void> | undefined {
  return client?.stop();
}

function serverOptions(context: vscode.ExtensionContext): ServerOptions {
  const settings = vscode.workspace.getConfiguration("fibra");
  const server = settings.get<string>("serverPath") || context.asAbsolutePath("server/Fibra.LanguageServer.dll");
  return { command: settings.get<string>("dotnetPath") || "dotnet", args: [server] };
}

function clientOptions(context: vscode.ExtensionContext): LanguageClientOptions {
  // The server reads C# and CSS files from disk, so it needs to know when one is saved. The last pattern is for restored packages.
  const watchers = ["**/*.{csxm,cs,module.css,csproj,props,targets}", "**/obj/project.assets.json"].map(pattern => vscode.workspace.createFileSystemWatcher(pattern));
  context.subscriptions.push(...watchers);
  return { documentSelector: [{ language: "csxm", scheme: "file" }], synchronize: { fileEvents: watchers } };
}
