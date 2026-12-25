package fibra.rider

import com.intellij.openapi.editor.Document
import com.intellij.openapi.fileEditor.FileDocumentManager
import com.intellij.openapi.project.Project
import com.intellij.platform.lsp.api.LspClient
import com.intellij.platform.lsp.api.LspClientManager
import com.intellij.platform.lsp.api.LspServerState
import org.eclipse.lsp4j.Position
import org.eclipse.lsp4j.TextDocumentPositionParams
import org.eclipse.lsp4j.jsonrpc.services.JsonRequest
import org.eclipse.lsp4j.services.LanguageServer
import java.util.concurrent.CompletableFuture

/** The protocol, and the one request that isn't in it. */
internal interface FibraLanguageServer : LanguageServer {
    /** What to insert after the ">" that was just typed. */
    @JsonRequest("fibra/closeTag")
    fun closeTag(params: TextDocumentPositionParams): CompletableFuture<String?>
}

internal fun runningClient(project: Project): LspClient? =
    LspClientManager.getInstance(project).getClients(FibraIntegrationProvider::class.java).firstOrNull { it.state == LspServerState.Running }

internal fun LspClient.paramsAt(document: Document, offset: Int): TextDocumentPositionParams? {
    val file = FileDocumentManager.getInstance().getFile(document) ?: return null
    val line = document.getLineNumber(offset)
    return TextDocumentPositionParams(getDocumentIdentifier(file), Position(line, offset - document.getLineStartOffset(line)))
}
