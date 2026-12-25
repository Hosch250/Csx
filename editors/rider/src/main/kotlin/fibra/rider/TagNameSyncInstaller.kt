package fibra.rider

import com.intellij.openapi.command.CommandListener
import com.intellij.openapi.editor.event.EditorFactoryEvent
import com.intellij.openapi.editor.event.EditorFactoryListener
import com.intellij.openapi.editor.ex.EditorEx
import com.intellij.openapi.editor.ex.util.EditorUtil
import com.intellij.openapi.util.Disposer

internal class TagNameSyncInstaller : EditorFactoryListener {
    override fun editorCreated(event: EditorFactoryEvent) {
        val editor = event.editor as? EditorEx ?: return
        val project = editor.project ?: return
        if (editor.isViewer || !FibraFiles.isCsxm(editor.virtualFile)) return

        val sync = TagNameSync(project, editor)
        val untilClosed = Disposer.newDisposable("Fibra tag names")
        EditorUtil.disposeWithEditor(editor, untilClosed)
        editor.caretModel.addCaretListener(sync, untilClosed)
        project.messageBus.connect(untilClosed).subscribe(CommandListener.TOPIC, sync)
    }
}
