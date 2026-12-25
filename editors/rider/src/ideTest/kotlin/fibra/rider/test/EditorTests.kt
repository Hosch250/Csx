package fibra.rider.test

import com.intellij.codeInsight.intention.impl.ShowIntentionActionsHandler
import com.intellij.openapi.actionSystem.IdeActions
import com.intellij.openapi.command.undo.UndoManager
import com.intellij.openapi.fileEditor.FileEditorManager
import com.intellij.psi.PsiDocumentManager
import kotlinx.coroutines.delay
import org.eclipse.lsp4j.RenameParams

/** The same features as in the VS Code extension's tests. */
internal val editorTests = mapOf<String, suspend TestEditor.() -> Unit>(
    "correct code has no errors" to {
        open("TodoApp.csxm")
        delay(2000)
        expect(problems().map { it.description }, emptyList())
    },
    "hover shows a component's props" to {
        open("TodoApp.csxm")
        val hover = hover(at("<New|Todo onAdd")).orEmpty()
        check("Node NewTodo(Action<string> onAdd)" in hover) { hover }
    },
    "go to definition crosses files and projects" to {
        val targets = listOf(
            Triple("TodoApp.csxm", "<Todo|Item key", "TodoItem.csxm"),
            Triple("TodoApp.csxm", "TodoHooks.Use|Todos", "TodoHooks.cs"),
            Triple("LazyPage.csxm", "<LazyCharts.Bar|Chart title", "BarChart.csxm"),
        )
        for ((file, from, to) in targets) {
            open(file)
            moveTo(from)
            // Nothing happens while the language server is busy with restored packages, so ask again.
            var asked = 0
            until("$to to open") {
                if (asked++ % 100 == 0) act(IdeActions.ACTION_GOTO_DECLARATION)
                FileEditorManager.getInstance(project).selectedFiles.any { it.name == to }
            }
        }
    },
    "completion offers props, tags and C#" to {
        open("TodoApp.csxm")
        for ((where, expected) in listOf("<TodoList |todos" to "key", "<|NewTodo onAdd" to "ErrorBoundary", "todos.|Count - active" to "FindAll")) {
            moveTo(where)
            act(IdeActions.ACTION_CODE_COMPLETION)
            until("'$expected' at $where") { expected in suggestions() }
            act(IdeActions.ACTION_EDITOR_ESCAPE)
        }
    },
    "an Emmet abbreviation expands" to {
        open("Counter.csxm")
        moveTo("|<p>Current")
        type("ul>li.x*2")
        act(IdeActions.ACTION_CODE_COMPLETION)
        until("the suggestion") { suggestions().isNotEmpty() || "<ul>" in text }
        if ("<ul>" !in text) act(IdeActions.ACTION_CHOOSE_LOOKUP_ITEM)
        until("the elements") { "<ul>\n        <li className=\"x\"></li>\n        <li className=\"x\"></li>\n      </ul>" in text }
    },
    "a type from another namespace is completed with its using directive" to {
        open("Counter.csxm")
        moveTo("{count|}</p>")
        type(" + StringBuilde")
        act(IdeActions.ACTION_CODE_COMPLETION)
        until("the suggestion") { "StringBuilder" in suggestions() || "StringBuilder}" in text }
        if ("StringBuilder}" !in text) act(IdeActions.ACTION_CHOOSE_LOOKUP_ITEM)
        until("the using directive") { "using System.Text;" in text && "{count + StringBuilder}" in text }
    },
    "typing shows errors, and closes tags" to {
        open("Counter.csxm")
        moveTo("|<p>Current")
        type("<div")
        until("an error") { problems().isNotEmpty() }
        type(">")
        until("the close tag") { "<div></div><p>" in text }
        expect(caret, at("<div>|</div>"))
        until("no errors") { problems().isEmpty() }
    },
    "both tags change together, also when undoing" to {
        open("Counter.csxm")
        val original = text
        moveTo("<p|>Current")
        delay(1500) // the names are asked for after a moment
        type("re")
        check("<pre>Current count: {count}</pre>" in text) { text }
        act(IdeActions.ACTION_EDITOR_BACKSPACE)
        check("<pr>Current count: {count}</pr>" in text) { text }
        type("e id")
        check("<pre id>Current count: {count}</pre>" in text) { text }
        val undo = UndoManager.getInstance(project)
        val editor = FileEditorManager.getInstance(project).selectedEditor
        // Not further: Rider would ask whether to undo what an earlier test did.
        repeat(10) { if (text != original) undo.undo(editor) }
        expect(text, original)
    },
    "a quick fix changes the markup" to {
        open("Effects.csxm")
        val original = text
        val start = at("|<output>{(tenths")
        replace(start, start + "<output>".length, "<output class=\"x\">")
        editor.caretModel.moveToOffset(start + 10)
        until("the error") { problems().any { "className" in it.description.orEmpty() } }
        val file = checkNotNull(PsiDocumentManager.getInstance(project).getPsiFile(document))
        // The first question makes Rider ask the language server.
        fun findFix() = quickFixes().firstOrNull { it.isAvailable(project, editor, file) && it.text == "Change to 'className'" }
        until("the quick fix") { findFix() != null }
        val fix = findFix()!!
        ShowIntentionActionsHandler.chooseActionAndInvoke(file, editor, fix, fix.text)
        until("the change") { text == original.replace("<output>{(tenths", "<output className=\"x\">{(tenths") }
    },
    "formatting indents markup and C#" to {
        open("Counter.csxm")
        val original = text
        replace(0, text.length, original.replace(Regex("(?m)^ +"), "").replace("count + 1", "count+1"))
        act(IdeActions.ACTION_EDITOR_REFORMAT)
        until("the formatted text") { text == original }

        val wide = original.replace(Regex("(?m)^ +")) { it.value + it.value }
        replace(0, text.length, wide.replace("    var", "var"))
        act(IdeActions.ACTION_EDITOR_REFORMAT)
        until("the formatted text with the file's own indentation") { text == wide }
    },
    "rename covers every file" to {
        open("TodoItem.csxm")
        val at = params(at("(Todo to|do,"))
        val edit = checkNotNull(client.sendRequest { it.textDocumentService.rename(RenameParams(at.textDocument, at.position, "entry")) })
        val changes = edit.changes.entries.associate { (uri, edits) -> uri.substringAfterLast('/') to edits.size }
        expect(changes["TodoApp.csxm"], 1)
        check(changes.getValue("TodoItem.csxm") > 5) { changes.toString() }
    },
)
