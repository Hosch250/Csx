package fibra.rider

import org.jetbrains.plugins.textmate.api.TextMateBundleProvider
import org.jetbrains.plugins.textmate.api.TextMateBundleProvider.PluginBundle

/** Colors, brackets and comments, before the language server has started. */
internal class FibraBundleProvider : TextMateBundleProvider {
    override fun getBundles() = listOf(PluginBundle("Fibra", FibraFiles.textMateBundle))
}
