package fibra.rider

import com.intellij.openapi.vfs.VirtualFile
import com.intellij.platform.lsp.api.customization.LspCustomization
import com.intellij.platform.lsp.api.customization.LspFormattingSupport

internal class FibraCustomization : LspCustomization() {
    override val completionCustomizer = SnippetIndentation()

    override val formattingCustomizer = object : LspFormattingSupport() {
        // Rider has no formatter of its own for these files.
        override fun shouldFormatThisFileExclusivelyByServer(file: VirtualFile, ideCanFormatThisFileItself: Boolean, serverExplicitlyWantsToFormatThisFile: Boolean) = true
    }
}
