import * as vscode from "vscode";
import { LanguageClient, type LanguageClientOptions, type ServerOptions } from "vscode-languageclient/node";
import { registerTagClosing } from "./tagClosing";

let client: LanguageClient | undefined;

export async function activate(context: vscode.ExtensionContext): Promise<void> {
  context.subscriptions.push(vscode.commands.registerCommand("fibra.restartServer", () => client?.restart()));

  client = new LanguageClient("fibra", "Fibra", serverOptions(context), clientOptions);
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

const clientOptions: LanguageClientOptions = { documentSelector: [{ language: "csxm", scheme: "file" }] };
