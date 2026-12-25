package fibra.rider

import com.intellij.codeInsight.completion.CompletionParameters
import com.intellij.codeInsight.lookup.LookupElement
import com.intellij.openapi.editor.Document
import com.intellij.platform.lsp.api.customization.LspCompletionSupport
import org.eclipse.lsp4j.CompletionItem
import org.eclipse.lsp4j.InsertTextFormat
import org.eclipse.lsp4j.InsertTextMode

/** Indents the lines of a snippet, such as an expanded Emmet abbreviation. Rider inserts it the way it comes from the server. */
internal class SnippetIndentation : LspCompletionSupport() {
    override fun createLookupElement(parameters: CompletionParameters, item: CompletionItem): LookupElement? {
        val edit = item.textEdit?.left
        // The mode says that it's done, if Rider asks for the same item again.
        if (edit != null && item.insertTextFormat == InsertTextFormat.Snippet && item.insertTextMode != InsertTextMode.AsIs) {
            edit.newText = indent(edit.newText, parameters.editor.document, edit.range.start.line)
            item.insertTextMode = InsertTextMode.AsIs
        }
        return super.createLookupElement(parameters, item)
    }

    private fun indent(snippet: String, document: Document, line: Int): String {
        val start = document.getLineStartOffset(line)
        val ofLine = document.charsSequence.subSequence(start, document.getLineEndOffset(line)).takeWhile { it == ' ' || it == '\t' }
        val level = indentSizeOf(document.charsSequence.lineSequence())?.let(" "::repeat) ?: "\t"
        return snippet.replace("\t", level).replace("\n", "\n$ofLine")
    }
}
