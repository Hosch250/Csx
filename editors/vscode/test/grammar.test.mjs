import assert from "node:assert/strict";
import fs from "node:fs";
import { test } from "node:test";
import { loadGrammar, tokenize } from "./tokenize.mjs";

const grammar = await loadGrammar(process.env.CSHARP_GRAMMAR);
const samples = new URL("../../../samples/", import.meta.url);

/** The names in tags, and what kind of name each is. */
const tags = source => tokenize(grammar, source)
  .filter(([, scopes]) => scopes.some(s => s.startsWith("entity.name.tag.csxm") || s.startsWith("support.class.component")))
  .map(([text, scopes]) => (scopes.some(s => s.startsWith("support")) ? "C:" : "") + text);

test("markup starts where an expression can", () => {
  assert.deepEqual(tags("Node A() => <p/>;"), ["p"]);
  assert.deepEqual(tags("Node A() { return <p>x</p>; }"), ["p", "p"]);
  assert.deepEqual(tags("Node A() => ok ? <a/> : <Ui.Button>x</Ui.Button>;"), ["a", "C:Ui.Button", "C:Ui.Button"]);
  assert.deepEqual(tags("Node A() => <ul>{items.Select(i => <li key={i}>{i}</li>)}</ul>;"), ["ul", "li", "li", "ul"]);
  assert.deepEqual(tags("Node A() => <X fallback={<p>…</p>}><b/></X>;"), ["C:X", "p", "p", "b", "C:X"]);
  assert.deepEqual(tags("Node A() => <ul>{from i in items select <li key={i}/>}</ul>;"), ["ul", "li", "ul"]);
  assert.deepEqual(tags("Node A() => <Table<Order> rows={rows}><b/></Table>;"), ["C:Table", "b", "C:Table"]);
});

test("a query ends with its hole", () => {
  const tokens = tokenize(grammar, "Node A() => <ul>{from i in all let s = new { i } where i > 1 from j in s select <li key={j}>{j}</li>}</ul>; int select;");
  const queryWords = tokens.filter(([, scopes]) => scopes.some(s => s.startsWith("keyword.operator.expression.query"))).map(([text]) => text.trim());
  assert.deepEqual(queryWords, ["from", "in", "let", "where", "from", "in", "select"]);
});

test("a comparison and type arguments aren't markup", () => {
  assert.deepEqual(tags("Node A(List<Todo> a, int b) => b <c ? null : F<int>(b < 3);"), []);
  assert.deepEqual(tags('// <p>\nvar s = "a, <b>";'), []);
});

test("C# continues after markup", () => {
  for (const file of fs.globSync("**/*.csxm", { cwd: samples })) {
    const depths = tokenize(grammar, fs.readFileSync(new URL(file.replaceAll("\\", "/"), samples), "utf8") + "\nend").at(-1)[1];
    assert.ok(depths.every(scope => !scope.startsWith("meta.")), `${file}: ${depths}`);
  }
});
