package fibra.rider

import com.intellij.ide.plugins.PluginManager
import com.intellij.openapi.util.IconLoader
import com.intellij.openapi.vfs.VirtualFile
import java.nio.file.Path

/** What the plugin brings along, and the files it is for. */
internal object FibraFiles {
    val icon = IconLoader.getIcon("/icons/fibra.svg", FibraFiles::class.java)

    private val folder: Path get() = checkNotNull(PluginManager.getPluginByClass(FibraFiles::class.java)).pluginPath
    val server: Path get() = folder.resolve("server/Fibra.LanguageServer.dll")
    val textMateBundle: Path get() = folder.resolve("textmate")

    fun isCsxm(file: VirtualFile?) = file?.extension.equals("csxm", ignoreCase = true)
}
