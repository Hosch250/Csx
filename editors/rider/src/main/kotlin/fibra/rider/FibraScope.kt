package fibra.rider

import com.intellij.openapi.components.Service
import kotlinx.coroutines.CoroutineScope

/** Where requests run, so that they end with the project. */
@Service(Service.Level.PROJECT)
internal class FibraScope(val scope: CoroutineScope)
