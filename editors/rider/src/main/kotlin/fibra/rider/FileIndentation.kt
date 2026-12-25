package fibra.rider

import com.intellij.openapi.fileEditor.FileDocumentManager
import com.intellij.openapi.project.Project
import com.intellij.openapi.vfs.VirtualFile
import com.intellij.psi.codeStyle.CodeStyleSettings
import com.intellij.psi.codeStyle.CommonCodeStyleSettings.IndentOptions
import com.intellij.psi.PsiFile
import com.intellij.psi.codeStyle.FileIndentOptionsProvider
import com.intellij.psi.codeStyle.modifier.CodeStyleSettingsModifier
import com.intellij.psi.codeStyle.modifier.CodeStyleStatusBarUIContributor
import com.intellij.psi.codeStyle.modifier.TransientCodeStyleSettings

/** What new apps use. */
private const val DEFAULT_SIZE = 2

/** Enough to tell, and quick in a long file. */
private const val LINES_TO_READ = 1000

/** Indents like the rest of the file. Rider only finds that out for languages that it formats itself. */
internal class FileIndentation : FileIndentOptionsProvider() {
    override fun getIndentOptions(project: Project, settings: CodeStyleSettings, file: VirtualFile): IndentOptions? {
        if (!FibraFiles.isCsxm(file)) return null
        val text = FileDocumentManager.getInstance().getDocument(file)?.charsSequence ?: return null
        val size = indentSizeOf(text.lineSequence())
        return IndentOptions().apply {
            USE_TAB_CHARACTER = size == null
            if (size == null) return@apply
            INDENT_SIZE = size
            TAB_SIZE = size
            CONTINUATION_INDENT_SIZE = size
        }
    }
}

/**
 * Rider asks the language server to format with the size for all files of a type. This puts the size for the file in its
 * place. The server itself looks at the .editorconfig, which Rider ignores for these files.
 */
internal class FormattingIndentation : CodeStyleSettingsModifier {
    override fun modifySettings(settings: TransientCodeStyleSettings, file: PsiFile): Boolean {
        val csxm = file.virtualFile?.takeIf(FibraFiles::isCsxm) ?: return false
        // The first one wins, as when typing. In settings.applyIndentOptionsFromProviders, it's the last.
        val options = FileIndentOptionsProvider.EP_NAME.extensionList.firstNotNullOfOrNull { it.getIndentOptions(file.project, settings, csxm) } ?: return false
        settings.getIndentOptions(csxm.fileType).copyFrom(options)
        return true
    }

    override fun getName() = "Fibra"
    override fun getStatusBarUiContributor(settings: TransientCodeStyleSettings): CodeStyleStatusBarUIContributor? = null
}

/** The number of spaces of one level, or null for tabs. */
internal fun indentSizeOf(lines: Sequence<String>): Int? {
    val indents = lines.take(LINES_TO_READ).filter { it.isNotBlank() }.map { line -> line.takeWhile { it == ' ' || it == '\t' } }.filter { it.isNotEmpty() }.toList()
    if (indents.count { it[0] == '\t' } > indents.size / 2) return null
    // A single space is the continuation of a comment.
    return indents.filter { it[0] == ' ' && it.length > 1 }.minOfOrNull { it.length } ?: DEFAULT_SIZE
}
