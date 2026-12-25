package fibra.rider

import com.intellij.codeInsight.editorActions.TypedHandlerDelegate
import com.intellij.openapi.application.EDT
import com.intellij.openapi.command.WriteCommandAction
import com.intellij.openapi.components.service
import com.intellij.openapi.editor.Editor
import com.intellij.openapi.project.Project
import com.intellij.platform.lsp.api.LspClient
import com.intellij.psi.PsiFile
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext

/** Adds "</div>" when the user types the ">" of "<div>". */
internal class TagClosing : TypedHandlerDelegate() {
    override fun charTyped(c: Char, project: Project, editor: Editor, file: PsiFile): Result {
        if (c != '>' || !FibraFiles.isCsxm(file.virtualFile) || !FibraSettings.current.autoCloseTags) return Result.CONTINUE
        val client = runningClient(project) ?: return Result.CONTINUE
        project.service<FibraScope>().scope.launch(Dispatchers.EDT) { close(project, editor, client) }
        return Result.CONTINUE
    }

    private suspend fun close(project: Project, editor: Editor, client: LspClient) {
        if (editor.isDisposed) return
        val document = editor.document
        val offset = editor.caretModel.offset
        val stamp = document.modificationStamp
        val params = client.paramsAt(document, offset) ?: return
        val closeTag = withContext(Dispatchers.Default) { client.sendRequest { (it as FibraLanguageServer).closeTag(params) } } ?: return

        // Too late if the user typed on in the meantime.
        if (editor.isDisposed || document.modificationStamp != stamp || editor.caretModel.offset != offset || editor.selectionModel.hasSelection()) return
        // The caret stays in front of it.
        WriteCommandAction.writeCommandAction(project).withName("Close Tag").withGroupId("fibra.closeTag").run<RuntimeException> { document.insertString(offset, closeTag) }
    }
}
