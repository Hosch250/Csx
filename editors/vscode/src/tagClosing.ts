import * as vscode from "vscode";
import type { LanguageClient } from "vscode-languageclient/node";

/** Adds "</div>" when the user types the ">" of "<div>". */
export function registerTagClosing(client: LanguageClient): vscode.Disposable {
  return vscode.workspace.onDidChangeTextDocument(async ({ document, contentChanges, reason }) => {
    const [change] = contentChanges;
    if (document.languageId !== "csxm" || reason !== undefined || contentChanges.length !== 1 || change.text !== ">") return;
    if (!vscode.workspace.getConfiguration("fibra", document).get<boolean>("autoCloseTags")) return;

    const editor = vscode.window.activeTextEditor;
    if (editor?.document !== document || !client.isRunning()) return;
    const position = change.range.start.translate(0, 1);
    const version = document.version;
    // The client may be told about this change after us, and must send it to the server before our request.
    await new Promise(resolve => setTimeout(resolve));
    const closeTag = await client.sendRequest<string | null>("fibra/closeTag", {
      textDocument: client.code2ProtocolConverter.asTextDocumentIdentifier(document),
      position: client.code2ProtocolConverter.asPosition(position),
    });
    // Too late if the user typed on in the meantime.
    if (!closeTag || document.version !== version || !editor.selection.isEmpty || !editor.selection.active.isEqual(position)) return;
    // No undo step between it and the ">".
    await editor.edit(edit => edit.insert(position, closeTag), { undoStopBefore: false, undoStopAfter: false });
    if (document.version === version + 1) editor.selection = new vscode.Selection(position, position);
  });
}
