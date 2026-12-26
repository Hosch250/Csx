import org.jetbrains.intellij.platform.gradle.tasks.PrepareSandboxTask

plugins {
    id("org.jetbrains.kotlin.jvm") version "2.4.21"
    id("org.jetbrains.intellij.platform") version "2.20.1"
}

group = "fibra"
version = providers.fileContents(layout.projectDirectory.file("../../src/Fibra.Sdk/Sdk/Fibra.Version.props")).asText.get()
    .substringAfter("<FibraVersion>").substringBefore("</FibraVersion>")

repositories {
    mavenCentral()
    intellijPlatform { defaultRepositories() }
}

dependencies {
    intellijPlatform {
        // An installed Rider saves a download of over a gigabyte.
        val installed = providers.environmentVariable("RIDER_PATH")
        if (installed.isPresent) local(installed) else rider("2026.3.2") { useInstaller = false }
        bundledPlugin("org.jetbrains.plugins.textmate")
    }
}

kotlin { jvmToolchain(25) }

// A plugin of its own, which only the task testInRider installs. Rider's services need an open solution, so its test framework can't run them.
val ideTest = sourceSets.create("ideTest") {
    compileClasspath += sourceSets.main.get().run { output + compileClasspath }
}
kotlin.target.compilations.run { getByName("ideTest").associateWith(getByName("main")) }
val ideTestJar = tasks.register<Jar>("ideTestJar") {
    archiveClassifier = "ide-test"
    from(ideTest.output.classesDirs)
    // As a resource, it would be replaced by the main plugin's.
    from("src/ideTest/plugin.xml") { into("META-INF") }
}

intellijPlatform {
    buildSearchableOptions = false
    pluginConfiguration {
        ideaVersion {
            // The first with the LSP client's current names.
            sinceBuild = "262"
            untilBuild = provider { null }
        }
    }
}

val publishServer = tasks.register<Exec>("publishServer") {
    description = "Builds the language server, which is the same as the one for VS Code."
    val output = layout.buildDirectory.dir("server")
    commandLine("dotnet", "publish", "../../src/Fibra.LanguageServer", "-c", "Release", "-o", output.get().asFile.path, "--nologo", "-v", "q")
    outputs.dir(output)
    // dotnet knows what is up to date.
    outputs.upToDateWhen { false }
}

tasks.withType<PrepareSandboxTask>().configureEach {
    into(pluginName) { from("../../LICENSE") }
    into(pluginName.map { "$it/server" }) { from(publishServer) }
    // Rider reads the grammar and the brackets from the files of the VS Code extension.
    into(pluginName.map { "$it/textmate" }) {
        from("../vscode") { include("package.json", "language-configuration.json", "syntaxes/*") }
    }
}

intellijPlatformTesting.runIde.register("testInRider") {
    prepareSandboxTask { into("fibra-rider-test/lib") { from(ideTestJar) } }
    task {
        description = "Starts Rider with settings of its own, opens this repo in it, and runs the checks in src/ideTest."
        val report = layout.buildDirectory.file("ide-test.txt").get().asFile
        args(file("../../Fibra.slnx").path)
        environment("FIBRA_TEST_REPORT", report.path)
        environment("FIBRA_TEST_FILTER", providers.environmentVariable("FIBRA_TEST_FILTER").getOrElse(""))
        jvmArgs("-Didea.trust.all.projects=true", "-Dide.show.tips.on.startup.default.value=false", "-Djb.consents.confirmation.enabled=false", "-Djb.privacy.policy.text=<!--999.999-->")
        doFirst { report.delete() }
        doLast {
            val results = if (report.exists()) report.readText() else "The tests didn't start."
            println(results)
            if ("FAILED" in results || !results.endsWith("done\n")) throw GradleException("Not all tests passed.")
        }
    }
}
