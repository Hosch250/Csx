package fibra.rider.test

import com.intellij.codeInsight.daemon.impl.HighlightInfo
import com.intellij.codeInsight.intention.IntentionAction
import com.intellij.codeInsight.lookup.LookupManager
import com.intellij.ide.DataManager
import com.intellij.lang.annotation.HighlightSeverity
import com.intellij.openapi.actionSystem.ActionManager
import com.intellij.openapi.actionSystem.ActionPlaces
import com.intellij.openapi.actionSystem.ex.ActionUtil
import com.intellij.openapi.command.WriteCommandAction
import com.intellij.openapi.editor.Editor
import com.intellij.openapi.editor.actionSystem.TypedAction
import com.intellij.openapi.editor.impl.DocumentMarkupModel
import com.intellij.openapi.fileEditor.FileDocumentManager
import com.intellij.openapi.fileEditor.FileEditorManager
import com.intellij.openapi.fileEditor.OpenFileDescriptor
import com.intellij.openapi.project.Project
import com.intellij.openapi.project.guessProjectDir
import com.intellij.openapi.vfs.LocalFileSystem
import com.intellij.platform.lsp.api.LspClient
import fibra.rider.paramsAt
import fibra.rider.runningClient
import kotlinx.coroutines.delay
import org.eclipse.lsp4j.HoverParams
import org.eclipse.lsp4j.TextDocumentPositionParams
import java.nio.file.Files
import java.nio.file.Path

/** Uses the editor as a person does. Nothing is saved. Runs on the UI thread. */
internal class TestEditor(val project: Project) {
    lateinit var editor: Editor
        private set
    val document get() = editor.document
    val text get() = document.text
    val caret get() = editor.caretModel.offset
    val client: LspClient get() = checkNotNull(runningClient(project)) { "The language server isn't running." }

    /** Opens one of the samples. The language server has to load all projects first. */
    suspend fun open(name: String) {
        val samples = Path.of(project.guessProjectDir()!!.path, "samples")
        val path = Files.walk(samples).use { files -> files.filter { it.fileName.toString() == name }.findFirst().get() }
        val file = checkNotNull(LocalFileSystem.getInstance().refreshAndFindFileByNioFile(path))
        editor = checkNotNull(FileEditorManager.getInstance(project).openTextEditor(OpenFileDescriptor(project, file), true))
        editor.contentComponent.requestFocusInWindow()
        until("the language server to know the projects", 120) { hoversComponent() }
    }

    /** On the first component's name, which needs the compiled project. */
    private suspend fun hoversComponent() = runningClient(project) != null && hover(text.indexOf("Node ") + "Node ".length) != null

    fun params(offset: Int): TextDocumentPositionParams = checkNotNull(client.paramsAt(document, offset))

    suspend fun hover(offset: Int): String? = params(offset).let { at ->
        client.sendRequest { it.textDocumentService.hover(HoverParams(at.textDocument, at.position)) }?.contents?.right?.value
    }

    /** The offset of "|" in the given piece of the document's text. */
    fun at(marked: String): Int {
        val start = text.indexOf(marked.replace("|", ""))
        check(start >= 0) { "'$marked' isn't in the file:\n$text" }
        return start + marked.indexOf('|')
    }

    fun moveTo(marked: String) = editor.caretModel.moveToOffset(at(marked))

    suspend fun type(characters: String) {
        for (character in characters) {
            TypedAction.getInstance().actionPerformed(editor, character, DataManager.getInstance().getDataContext(editor.contentComponent))
            delay(30)
        }
    }

    fun act(actionId: String) {
        val context = DataManager.getInstance().getDataContext(editor.contentComponent)
        ActionUtil.invokeAction(ActionManager.getInstance().getAction(actionId), context, ActionPlaces.UNKNOWN, null, null)
    }

    fun replace(start: Int, end: Int, with: String) = WriteCommandAction.runWriteCommandAction(project) { document.replaceString(start, end, with) }

    /** What the user sees underlined, from warnings on. */
    fun problems(): List<HighlightInfo> = DocumentMarkupModel.forDocument(document, project, true).allHighlighters
        .mapNotNull { HighlightInfo.fromRangeHighlighter(it) }.filter { it.severity >= HighlightSeverity.WARNING }

    fun quickFixes(): List<IntentionAction> =
        problems().flatMap { problem -> buildList { problem.findRegisteredQuickFix<Any> { descriptor, _ -> add(descriptor.action); null } } }

    fun suggestions(): List<String> = LookupManager.getActiveLookup(editor)?.items.orEmpty().map { it.lookupString }

    suspend fun until(what: String, seconds: Int = 20, isTrue: suspend () -> Boolean) {
        repeat(seconds * 20) {
            if (isTrue()) return
            delay(50)
        }
        error("Waited too long for $what. Problems: ${problems().map { it.description }}. Suggestions: ${suggestions().take(20)}. The text:\n$text")
    }

    /** Drops every edit, so that a test that failed halfway doesn't break the next. */
    fun revert() {
        LookupManager.hideActiveLookup(project)
        val documents = FileDocumentManager.getInstance()
        documents.unsavedDocuments.forEach(documents::reloadFromDisk)
        FileEditorManager.getInstance(project).run { openFiles.forEach(::closeFile) }
    }
}
