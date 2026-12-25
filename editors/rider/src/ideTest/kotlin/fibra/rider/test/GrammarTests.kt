package fibra.rider.test

import com.intellij.openapi.editor.highlighter.EditorHighlighterFactory
import com.intellij.testFramework.LightVirtualFile

/** The grammar is the VS Code extension's, which has its own tests. This is whether Rider's TextMate engine reads it the same way. */
internal val grammarTests = mapOf<String, suspend TestEditor.() -> Unit>(
    "markup is colored inside of code" to {
        expect(tags("Node A() => <p/>;"), listOf("p"))
        expect(tags("Node A() => <ul>{items.Select(i => <li key={i}>{i}</li>)}</ul>;"), listOf("ul", "li", "li", "ul"))
        expect(tags("Node A() => ok ? <a/> : <Ui.Button>x</Ui.Button>;"), listOf("a", "Ui.Button", "Ui.Button"))
    },
    "a comparison and type arguments aren't markup" to {
        expect(tags("Node A(List<Todo> a, int b) => b <c ? null : F<int>(b < 3);"), emptyList())
    },
    "code is colored as C#" to {
        val tokens = scopes("Node A() { return <p>{1}</p>; }")
        check(tokens.any { (text, scope) -> text == "return" && "keyword" in scope }) { tokens.toString() }
    },
)

private fun TestEditor.scopes(source: String): List<Pair<String, String>> {
    val highlighter = EditorHighlighterFactory.getInstance().createEditorHighlighter(project, LightVirtualFile("Test.csxm", source))
    highlighter.setText(source)
    val tokens = highlighter.createIterator(0)
    return buildList {
        while (!tokens.atEnd()) {
            add(source.substring(tokens.start, tokens.end) to tokens.tokenType.toString())
            tokens.advance()
        }
    }
}

private fun TestEditor.tags(source: String) =
    scopes(source).filter { (_, scope) -> "entity.name.tag.csxm" in scope || "support.class.component" in scope }.map { it.first }

internal fun <T> expect(actual: T, expected: T) = check(actual == expected) { "Expected $expected, but it was $actual" }
