package fibra.rider

import com.intellij.openapi.application.EDT
import com.intellij.openapi.application.runWriteAction
import com.intellij.openapi.command.CommandEvent
import com.intellij.openapi.command.CommandListener
import com.intellij.openapi.command.undo.UndoManager
import com.intellij.openapi.components.service
import com.intellij.openapi.editor.Editor
import com.intellij.openapi.editor.RangeMarker
import com.intellij.openapi.editor.event.CaretEvent
import com.intellij.openapi.editor.event.CaretListener
import com.intellij.openapi.project.Project
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import org.eclipse.lsp4j.LinkedEditingRangeParams
import org.eclipse.lsp4j.Range
import kotlin.time.Duration.Companion.milliseconds

/** Changes the name in one tag of an element when the user edits the other. Rider's LSP client doesn't do this. */
internal class TagNameSync(private val project: Project, private val editor: Editor) : CaretListener, CommandListener {
    private val document = editor.document
    private var asking: Job? = null

    /** The names in the open and the close tag, while the caret is in one of them. */
    private var names: List<RangeMarker> = emptyList()

    override fun caretPositionChanged(event: CaretEvent) {
        val offset = editor.caretModel.offset
        // While typing in a name, its marker grows, and there's no need to ask again.
        if (names.any { it.isValid && offset in it.startOffset..it.endOffset }) return
        forget()
        asking = project.service<FibraScope>().scope.launch(Dispatchers.EDT) {
            delay(100.milliseconds)
            if (!editor.isDisposed) names = ask(editor.caretModel.offset).map(::follow)
        }
    }

    private suspend fun ask(offset: Int): List<Range> {
        val client = runningClient(project) ?: return emptyList()
        val at = client.paramsAt(document, offset) ?: return emptyList()
        val stamp = document.modificationStamp
        val answer = withContext(Dispatchers.Default) {
            client.sendRequest { it.textDocumentService.linkedEditingRange(LinkedEditingRangeParams(at.textDocument, at.position)) }
        }
        return if (document.modificationStamp == stamp) answer?.ranges.orEmpty() else emptyList()
    }

    private fun follow(range: Range): RangeMarker {
        fun offsetOf(position: org.eclipse.lsp4j.Position) = document.getLineStartOffset(position.line) + position.character
        return document.createRangeMarker(offsetOf(range.start), offsetOf(range.end)).apply { isGreedyToLeft = true; isGreedyToRight = true }
    }

    /** In the user's command, so that one undo takes both changes back. */
    override fun beforeCommandFinished(event: CommandEvent) {
        if (event.document !== document || names.size != 2 || UndoManager.getInstance(project).isUndoOrRedoInProgress) return
        val offset = editor.caretModel.offset
        val (edited, other) = names.sortedByDescending { it.isValid && offset in it.startOffset..it.endOffset }
        if (!edited.isValid || !other.isValid || editor.caretModel.caretCount > 1) return forget()
        val name = document.getText(edited.textRange)
        // A space ends the name, and what follows is an attribute.
        if (!name.all { it.isLetterOrDigit() || it in "_-." }) return forget()
        if (name != document.getText(other.textRange)) runWriteAction { document.replaceString(other.startOffset, other.endOffset, name) }
    }

    private fun forget() {
        asking?.cancel()
        names.forEach(RangeMarker::dispose)
        names = emptyList()
    }
}
