package fibra.rider

import com.intellij.openapi.options.BoundConfigurable
import com.intellij.openapi.project.ProjectManager
import com.intellij.platform.lsp.api.LspClientManager
import com.intellij.ui.dsl.builder.AlignX
import com.intellij.ui.dsl.builder.bindSelected
import com.intellij.ui.dsl.builder.bindText
import com.intellij.ui.dsl.builder.panel

/** Settings | Languages & Frameworks | Fibra. The same settings as in VS Code. */
internal class FibraConfigurable : BoundConfigurable("Fibra") {
    override fun createPanel() = panel {
        val settings = FibraSettings.current
        row { checkBox("Add the close tag when typing the '>' of an open tag").bindSelected(settings::autoCloseTags) }
        row("dotnet command:") {
            textField().align(AlignX.FILL).bindText(settings::dotnetPath).comment("Runs the language server. Empty for the one in PATH. It needs the .NET 11 SDK.")
        }
        row("Language server:") {
            textField().align(AlignX.FILL).bindText(settings::serverPath).comment("Fibra.LanguageServer.dll, to use instead of the plugin's own.")
        }
    }

    override fun apply() {
        val before = FibraSettings.current.copy()
        super.apply()
        val after = FibraSettings.current
        if (before.dotnetPath == after.dotnetPath && before.serverPath == after.serverPath) return
        for (project in ProjectManager.getInstance().openProjects)
            LspClientManager.getInstance(project).stopAndRestartClientsIfNeeded(FibraIntegrationProvider::class.java)
    }
}
