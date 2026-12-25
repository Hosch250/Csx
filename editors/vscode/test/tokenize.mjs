// Colors a .csxm file as VS Code does. Prints each piece of text with its innermost scopes.
import fs from "node:fs";
import { createRequire } from "node:module";
import oniguruma from "vscode-oniguruma";
import textmate from "vscode-textmate";

const require = createRequire(import.meta.url);

/** @param {string} csharpGrammar VS Code's own extensions/csharp/syntaxes/csharp.tmLanguage.json */
export async function loadGrammar(csharpGrammar) {
  await oniguruma.loadWASM(fs.readFileSync(require.resolve("vscode-oniguruma/release/onig.wasm")).buffer);
  const files = {
    "source.csxm": new URL("../syntaxes/csxm.tmLanguage.json", import.meta.url),
    "source.cs": csharpGrammar,
  };
  const registry = new textmate.Registry({
    onigLib: Promise.resolve({ createOnigScanner: p => new oniguruma.OnigScanner(p), createOnigString: s => new oniguruma.OnigString(s) }),
    loadGrammar: async scope => files[scope] ? textmate.parseRawGrammar(fs.readFileSync(files[scope], "utf8"), "x.json") : null,
  });
  return registry.loadGrammar("source.csxm");
}

/** Every token that isn't blank, as [text, scopes]. */
export function tokenize(grammar, source) {
  let stack = textmate.INITIAL;
  return source.split(/\r?\n/).flatMap(line => {
    const result = grammar.tokenizeLine(line, stack);
    stack = result.ruleStack;
    return result.tokens.map(t => [line.slice(t.startIndex, t.endIndex), t.scopes]).filter(([text]) => text.trim());
  });
}
