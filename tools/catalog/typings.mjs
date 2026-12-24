// Loads the type definitions the catalog is generated from.
import path from "node:path";
import { readFileSync } from "node:fs";
import ts from "typescript";

/** Opens a .d.ts file and gives access to its interfaces, whether exported or global. */
function openTypings(name) {
  const file = path.resolve("node_modules", name);
  // The standard library is listed by hand, because opening lib.dom.d.ts itself turns the default one off.
  const program = ts.createProgram([file, path.resolve("node_modules/typescript/lib/lib.esnext.d.ts")], { strict: true, types: [], skipLibCheck: true });
  const checker = program.getTypeChecker();
  const source = program.getSourceFile(file);
  const module = checker.getSymbolAtLocation(source);
  const symbols = module
    ? checker.getExportsOfModule(module)
    : checker.getSymbolsInScope(source, ts.SymbolFlags.Interface | ts.SymbolFlags.Variable);
  return { checker, find: name => symbols.find(s => s.name === name), symbols };
}

export const reactTypings = () => openTypings("@types/react/index.d.ts");
export const cssTypings = () => openTypings("csstype/index.d.ts");
export const domTypings = () => openTypings("typescript/lib/lib.dom.d.ts");

/** The tables React keeps for attribute names and for CSS numbers without a unit. They aren't exported. */
export function reactDomTables() {
  const code = readFileSync("node_modules/react-dom/cjs/react-dom-client.development.js", "utf8");
  const pairs = /aliases = new Map\(\[([\s\S]*?)\]\s*\)/.exec(code)[1].matchAll(/\["([^"]+)",\s*"([^"]+)"\]/g);
  const aliases = new Map([...pairs].map(([, name, domName]) => [name, domName]));
  const unitless = /unitlessNumbers = new Set\(\s*"([^"]*)"/.exec(code)[1].split(" ");
  return { aliases, unitless };
}
