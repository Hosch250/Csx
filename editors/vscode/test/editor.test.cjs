// Runs inside VS Code, with the samples folder open. It never saves a file.
const assert = require("node:assert/strict");
const fs = require("node:fs");
const vscode = require("vscode");

const sleep = ms => new Promise(resolve => setTimeout(resolve, ms));

async function until(what, get, seconds = 60) {
  for (const end = Date.now() + seconds * 1000; Date.now() < end; await sleep(100)) {
    const result = await get();
    if (result) return result;
  }
  throw new Error(`Waited too long for ${what}. The text:\n${vscode.window.activeTextEditor?.document.getText()}`);
}

async function open(name) {
  const [uri] = await vscode.workspace.findFiles(`**/${name}`);
  return vscode.window.showTextDocument(await vscode.workspace.openTextDocument(uri));
}

/** The position of "|" in the given piece of the document's text. */
function at(document, marked) {
  const start = document.getText().indexOf(marked.replace("|", ""));
  assert.ok(start >= 0, `'${marked}' isn't in ${document.fileName}`);
  return document.positionAt(start + marked.indexOf("|"));
}

/** Types at the position of "|", one character at a time. */
async function type(editor, marked, text) {
  if (marked) {
    const caret = at(editor.document, marked);
    editor.selection = new vscode.Selection(caret, caret);
    await until("the caret to move", () => editor.selection.active.isEqual(caret), 5);
  }
  for (const character of text) await vscode.commands.executeCommand("type", { text: character });
}

/** Asks for suggestions, and takes the first once there is one. */
async function accept(isDone) {
  let asked = 0;
  await until("the suggestion to be taken", async () => {
    if (isDone()) return true;
    // Typing a letter only brings up suggestions while the window has the focus, and losing the focus closes them.
    if (Date.now() - asked > 3000) {
      await vscode.commands.executeCommand("editor.action.triggerSuggest");
      asked = Date.now();
    }
    await vscode.commands.executeCommand("acceptSelectedSuggestion");
    return isDone();
  }, 15);
}

/** Drops every edit, so that a test that failed halfway doesn't break the next. */
async function revertAll() {
  for (const document of vscode.workspace.textDocuments.filter(d => d.isDirty)) {
    await vscode.window.showTextDocument(document);
    await vscode.commands.executeCommand("workbench.action.revertAndCloseActiveEditor");
  }
}

const ask = (command, document, marked, ...more) => vscode.commands.executeCommand(command, document.uri, at(document, marked), ...more);
const nameOf = uri => uri.path.split("/").at(-1);

const tests = {
  async "correct code has no errors"() {
    const { document } = await open("TodoApp.csxm");
    // The hover is there once the projects are loaded.
    await until("a hover", async () => (await ask("vscode.executeHoverProvider", document, "<New|Todo onAdd")).length > 0);
    await sleep(1500);
    assert.deepEqual(vscode.languages.getDiagnostics(document.uri), []);
  },

  async "hover shows a component's props"() {
    const { document } = await open("TodoApp.csxm");
    const [hover] = await ask("vscode.executeHoverProvider", document, "<New|Todo onAdd");
    assert.match(hover.contents[0].value, /Node NewTodo\(Action<string> onAdd\)/);
  },

  async "go to definition crosses files and projects"() {
    const targets = [["TodoApp.csxm", "<Todo|Item key", "TodoItem.csxm"], ["TodoApp.csxm", "TodoHooks.Use|Todos", "TodoHooks.cs"], ["LazyPage.csxm", "<LazyCharts.Bar|Chart title", "BarChart.csxm"]];
    for (const [file, from, to] of targets) {
      const { document } = await open(file);
      const found = await ask("vscode.executeDefinitionProvider", document, from);
      assert.deepEqual(found.map(f => nameOf(f.uri ?? f.targetUri)), [to], from);
    }
  },

  async "styles: completion, and go to definition in the CSS file"() {
    const { document } = await open("TodoItem.csxm");
    const { items } = await ask("vscode.executeCompletionItemProvider", document, "TodoItemStyles.|Remove", ".");
    assert.ok(items.some(i => (i.label.label ?? i.label) === "IsDone"));
    const [found] = await ask("vscode.executeDefinitionProvider", document, "TodoItemStyles.Is|Done");
    const opened = await vscode.workspace.openTextDocument(found.uri ?? found.targetUri);
    assert.equal(nameOf(opened.uri), "TodoItem.module.css");
    assert.equal(opened.getText(found.range ?? found.targetSelectionRange), "is-done");
  },

  async "go to definition opens decompiled code"() {
    const { document } = await open("TodoApp.csxm");
    const [found] = await ask("vscode.executeDefinitionProvider", document, "todos.Find|All(t => !t");
    const opened = await vscode.workspace.openTextDocument(found.uri ?? found.targetUri);
    assert.equal(opened.getText(found.range ?? found.targetSelectionRange), "FindAll");
    assert.match(opened.lineAt(0).text, /Decompiled from System\.Collections\.Immutable\.dll/);
  },

  async "references and rename cover every file"() {
    const { document } = await open("TodoItem.csxm");
    const references = await ask("vscode.executeReferenceProvider", document, "Node Todo|Item(");
    assert.deepEqual(references.map(r => nameOf(r.uri)).sort(), ["TodoApp.csxm", "TodoItem.csxm"]);

    const edit = await ask("vscode.executeDocumentRenameProvider", document, "(Todo to|do,", "entry");
    const changes = Object.fromEntries(edit.entries().map(([uri, edits]) => [nameOf(uri), edits.length]));
    assert.equal(changes["TodoApp.csxm"], 1);
    assert.ok(changes["TodoItem.csxm"] > 5);
  },

  async "completion offers props, tags and C#"() {
    const { document } = await open("TodoApp.csxm");
    const labels = async (marked, trigger) => (await ask("vscode.executeCompletionItemProvider", document, marked, trigger)).items.map(i => i.label.label ?? i.label);
    // "todos" is the one at the caret. The others are set.
    assert.deepEqual((await labels("<TodoList |todos", " ")).sort(), ["key", "todos"]);
    assert.ok((await labels("<|NewTodo onAdd")).includes("ErrorBoundary"));
    assert.ok((await labels("todos.|Count - active")).includes("FindAll"));
  },

  async "names in C# have semantic colors"() {
    const { document } = await open("TodoApp.csxm");
    const tokens = await vscode.commands.executeCommand("vscode.provideDocumentSemanticTokens", document.uri);
    assert.ok(tokens.data.length > 100);
  },

  async "formatting indents markup and C#"() {
    const { document } = await open("Counter.csxm");
    const options = { tabSize: 2, insertSpaces: true };
    assert.deepEqual(await vscode.commands.executeCommand("vscode.executeFormatDocumentProvider", document.uri, options) ?? [], []);

    const original = document.getText();
    const edit = new vscode.WorkspaceEdit();
    edit.replace(document.uri, new vscode.Range(0, 0, document.lineCount, 0), original.replace(/^ +/gm, "").replace("count + 1", "count+1"));
    await vscode.workspace.applyEdit(edit);
    await vscode.commands.executeCommand("editor.action.formatDocument");
    await until("the formatted text", () => document.getText() === original, 10);
  },

  async "typing shows errors, and closes tags"() {
    const editor = await open("Counter.csxm");
    const { document } = editor;
    await type(editor, "|<p>Current", "<div");
    await until("an error", () => vscode.languages.getDiagnostics(document.uri).length > 0);
    await type(editor, null, ">");
    await until("the close tag", () => document.getText().includes("<div></div><p>"), 10);
    await until("no errors", () => vscode.languages.getDiagnostics(document.uri).length === 0);
    await until("the caret between the tags", () => editor.selection.active.isEqual(at(document, "<div>|</div>")), 5);

    await type(editor, "{co|unt}</p>", "x");
    const [error] = await until("an error", () => vscode.languages.getDiagnostics(document.uri).length === 1 && vscode.languages.getDiagnostics(document.uri));
    assert.equal(error.code, "CS0103");
    assert.equal(document.getText(error.range), "coxunt");
  },

  async "quick fixes change the markup and the C#"() {
    const { document } = await open("Effects.csxm");
    const original = document.getText();
    const mistakes = [["<output>{(tenths", "<output class=\"x\">{(tenths", "CSX0201", "Change to 'className'", "<output className=\"x\">{(tenths"], ["[isRunning]);", "[]);", "CSX1003", "Add 'isRunning' to the deps", "[isRunning]);"]];
    for (const [right, wrong, code, title, fixed] of mistakes) {
      const start = original.indexOf(right);
      const edit = new vscode.WorkspaceEdit();
      edit.replace(document.uri, new vscode.Range(document.positionAt(start), document.positionAt(start + right.length)), wrong);
      await vscode.workspace.applyEdit(edit);

      const [problem] = await until(code, () => vscode.languages.getDiagnostics(document.uri).some(d => d.code === code) && vscode.languages.getDiagnostics(document.uri));
      const actions = await vscode.commands.executeCommand("vscode.executeCodeActionProvider", document.uri, problem.range, "quickfix");
      const fix = actions.find(a => a.title === title);
      assert.ok(fix, `no fix for ${code} in ${actions.map(a => a.title)}`);
      await vscode.workspace.applyEdit(fix.edit);
      assert.equal(document.getText(), original.replace(right, fixed));

      await vscode.commands.executeCommand("workbench.action.files.revert");
      await until("the original text", () => document.getText() === original, 10);
    }
  },

  async "an Emmet abbreviation expands"() {
    const editor = await open("Counter.csxm");
    const { document } = editor;
    await type(editor, "|<p>Current", "ul>li.x*2");
    await accept(() => /<ul>\r?\n +<li className="x"><\/li>\r?\n +<li className="x"><\/li>\r?\n *<\/ul>/.test(document.getText()));
    // The caret is at the first stop, and tab goes to the next.
    await type(editor, null, "a");
    await vscode.commands.executeCommand("jumpToNextSnippetPlaceholder");
    await type(editor, null, "b");
    assert.match(document.getText(), /<li className="x">a<\/li>\s+<li className="x">b<\/li>/);
  },

  async "a type from another namespace is completed with its using directive"() {
    const editor = await open("Counter.csxm");
    const { document } = editor;
    await type(editor, "{count|}</p>", " + StringBuilde");
    await accept(() => /^using System\.Text;\r?$/m.test(document.getText()) && document.getText().includes("{count + StringBuilder}"));
  },

  async "a quick fix adds a using directive"() {
    const editor = await open("Counter.csxm");
    const { document } = editor;
    await editor.edit(edit => edit.insert(at(document, "{|count}</p>"), "new StringBuilder().Length + "));
    const [error] = await until("an error", () => vscode.languages.getDiagnostics(document.uri).length > 0 && vscode.languages.getDiagnostics(document.uri));
    const fixes = await vscode.commands.executeCommand("vscode.executeCodeActionProvider", document.uri, error.range, "quickfix");
    const fix = fixes.find(f => f.title === "using System.Text;");
    await vscode.workspace.applyEdit(fix.edit);
    await until("no errors", () => vscode.languages.getDiagnostics(document.uri).length === 0);
  },
};

exports.run = async () => {
  // VS Code's own messages would bury these on the console.
  const report = line => fs.appendFileSync(process.env.FIBRA_TEST_REPORT, line + "\n");
  const failed = [];
  for (const [name, test] of Object.entries(tests)) {
    if (!name.includes(process.env.FIBRA_TEST_FILTER ?? "")) continue;
    const start = Date.now();
    try {
      try { await test(); } finally { await revertAll(); }
      report(`ok     ${name} (${Date.now() - start} ms)`);
    } catch (error) {
      failed.push(name);
      report(`FAILED ${name}\n${error.stack}`);
    }
  }
  if (failed.length > 0) throw new Error(`${failed.length} failed`);
};
