package fibra.rider

import com.intellij.openapi.application.ApplicationManager
import com.intellij.openapi.components.PersistentStateComponent
import com.intellij.openapi.components.Service
import com.intellij.openapi.components.State
import com.intellij.openapi.components.Storage
import com.intellij.openapi.components.service

@Service
@State(name = "Fibra", storages = [Storage("fibra.xml")])
internal class FibraSettings : PersistentStateComponent<FibraSettings.Values> {
    /** An empty path stands for the default. */
    data class Values(var dotnetPath: String = "", var serverPath: String = "", var autoCloseTags: Boolean = true)

    private var values = Values()

    override fun getState() = values
    override fun loadState(state: Values) { values = state }

    companion object {
        val current: Values get() = ApplicationManager.getApplication().service<FibraSettings>().values
    }
}
