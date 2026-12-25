package fibra.rider.test

import com.intellij.ide.GeneralSettings
import com.intellij.ide.impl.ProjectUtil
import com.intellij.openapi.application.EDT
import com.intellij.openapi.application.ex.ApplicationEx.EXIT_CONFIRMED
import com.intellij.openapi.application.ex.ApplicationEx.FORCE_EXIT
import com.intellij.openapi.application.ex.ApplicationManagerEx
import com.intellij.openapi.project.Project
import com.intellij.openapi.startup.ProjectActivity
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import java.io.File
import kotlin.time.measureTimedValue

/** Runs the tests once the solution is open, writes what happened to FIBRA_TEST_REPORT, and closes Rider. */
internal class RunTests : ProjectActivity {
    override suspend fun execute(project: Project) {
        val report = File(System.getenv("FIBRA_TEST_REPORT") ?: return)
        // The tests edit the samples of this repo.
        GeneralSettings.getInstance().run { isAutoSaveIfInactive = false; isSaveOnFrameDeactivation = false }
        // Suggestions only stay open in a window that has the focus.
        withContext(Dispatchers.EDT) { ProjectUtil.focusProjectWindow(project, true) }
        val editor = TestEditor(project)
        val tests = grammarTests + editorTests
        for ((name, test) in tests.filterKeys { System.getenv("FIBRA_TEST_FILTER").orEmpty() in it }) {
            val (error, time) = measureTimedValue { runCatching { withContext(Dispatchers.EDT) { editor.test() } }.exceptionOrNull() }
            // Without this, every test that is left would fail with the same error.
            if (project.isDisposed) return report.appendText("FAILED $name: the project was closed.\n")
            runCatching { withContext(Dispatchers.EDT) { editor.revert() } }
            report.appendText(if (error == null) "ok     $name (${time.inWholeMilliseconds} ms)\n" else "FAILED $name\n${error.stackTraceToString().take(3000)}\n")
        }
        report.appendText("done\n")
        ApplicationManagerEx.getApplicationEx().exit(FORCE_EXIT or EXIT_CONFIRMED)
    }
}
