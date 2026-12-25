package fibra.rider

import com.intellij.openapi.project.Project
import com.intellij.openapi.vfs.VirtualFile
import com.intellij.platform.lsp.api.LspClient
import com.intellij.platform.lsp.api.LspIntegrationProvider
import com.intellij.platform.lsp.api.LspIntegrationProvider.LspClientStarter
import com.intellij.platform.lsp.api.lsWidget.LspClientWidgetItem

/** Starts the language server with the first .csxm file, and shows it in the status bar. */
internal class FibraIntegrationProvider : LspIntegrationProvider {
    override fun fileOpened(project: Project, file: VirtualFile, clientStarter: LspClientStarter) {
        if (FibraFiles.isCsxm(file)) clientStarter.ensureClientStarted(FibraClientDescriptor(project))
    }

    override fun createWidgetItem(lspClient: LspClient, currentFile: VirtualFile?) =
        LspClientWidgetItem(lspClient, currentFile, FibraFiles.icon, FibraConfigurable::class.java)
}
