// Fibra.Browser: C# classes for the browser's own API, from TypeScript's lib.dom.d.ts.
import ts from "typescript";
import { className, escape, pascal } from "./csharp.mjs";

const singletons = { Window: "window", Document: "document" }; // static classes, as in Document.Title
const others = ["Location", "History", "Navigator", "Storage", "Clipboard", "Screen", "MediaQueryList", "DOMTokenList", "DOMRect", "Blob",
  "File", "ShadowRoot", "ValidityState", "ResizeObserverEntry", "IntersectionObserverEntry", "MutationRecord", "DataTransfer",
  "Selection", "CSSStyleDeclaration", "Performance", "FontFaceSet", "FontFace"];
const elementBases = { Element: "JsObject", HTMLElement: "DomElement", SVGElement: "DomElement", SVGTextContentElement: "SvgElement" };
// Handled by hand (Window.cs, JsObject.cs), clashing with object's members, or covered by React-style props.
const skipped = new Set(["addEventListener", "removeEventListener", "dispatchEvent", "toString", "setTimeout", "setInterval",
  "clearTimeout", "clearInterval", "requestAnimationFrame", "cancelAnimationFrame", "queueMicrotask", "window", "self", "frames", "parent",
  "document", "event", "external", "captureEvents", "releaseEvents", "createElement", "createElementNS", "write", "writeln", "alert", "dataset"]);
const skippedOnWindow = new Set(["name", "top"]);
const obsoleteElements = /^HTML(Directory|Font|Frame|FrameSet|Marquee|OrSVG|TableDataCell|TableHeaderCell|Unknown)Element$/;
const listTypes = /^(NodeListOf|HTMLCollectionOf|ReadonlyArray|Array)$/;

export function generateBrowser(typings, output) {
  const { find, symbols } = typings;
  const elements = symbols.map(s => s.name).filter(name => /^HTML\w+Element$/.test(name) && !obsoleteElements.test(name)
    && find(name).declarations.some(ts.isInterfaceDeclaration));
  const generator = new Generator(typings, new Set([...others, ...elements, ...Object.keys(elementBases)]));

  for (const name of others) output.write(className(name), "Fibra.Browser", generator.classLines(name, "JsObject"));
  for (const [name, base] of Object.entries(elementBases)) output.write(generator.nameOf(name), "Fibra.Browser", generator.classLines(name, base));
  for (const name of elements) {
    const base = generator.baseOf(name);
    output.write(className(name), "Fibra.Browser", generator.classLines(name, className(base)));
  }
  for (const [name, global] of Object.entries(singletons)) output.write(name, "Fibra.Browser", generator.staticLines(name, global));
}

class Generator {
  constructor({ checker, find }, wrapped) {
    Object.assign(this, { checker, find, wrapped });
  }

  // "Element" is taken by Fibra's own.
  nameOf(name) { return name === "Element" || name === "Node" ? "DomElement" : className(name); }

  typeOf(name) { return this.checker.getDeclaredTypeOfSymbol(this.find(name)); }

  baseOf(name) {
    const base = this.checker.getBaseTypes(this.typeOf(name)).map(t => t.symbol.name).find(b => /^HTML(\w+)?Element$/.test(b));
    return base ?? "HTMLElement";
  }

  classLines(name, base) {
    const inherited = new Set();
    for (let b = this.interfaceBase(name); b; b = this.interfaceBase(b)) for (const p of this.properties(b)) inherited.add(p.name);
    const self = this.nameOf(name);
    const isLeaf = !["Element", "HTMLElement", "SVGElement", "HTMLMediaElement", "Blob"].includes(name);
    const members = this.members(this.properties(name).filter(p => !inherited.has(p.name)), self, false);
    const realBase = name === "File" ? "Blob" : base;
    return [
      `public ${isLeaf ? "sealed " : ""}partial class ${self}(IJsObject handle) : ${realBase}(handle), IJsWrapper<${self}>`, "{",
      `    public static ${realBase === "JsObject" ? "" : "new "}${self} Wrap(IJsObject handle) => new(handle);`, "", ...members, "}"];
  }

  interfaceBase(name) {
    if (name === "File") return "Blob";
    if (name === "HTMLElement" || name === "SVGElement") return "Element";
    if (name === "SVGTextContentElement") return "SVGElement";
    return /^HTML\w+Element$/.test(name) ? this.baseOf(name) : null;
  }

  staticLines(name, global) {
    const members = this.members(this.properties(name), name, true);
    return [`public static partial class ${name}`, "{",
      `    private static readonly JsGlobal Handle = new("${global}");`, "", ...members, "}"];
  }

  properties(name) { return this.checker.getPropertiesOfType(this.typeOf(name)); }

  members(properties, self, isStatic) {
    const lines = [];
    for (const property of properties) {
      if (skipped.has(property.name) || (isStatic && skippedOnWindow.has(property.name)) || !/^(?!aria[A-Z])[a-z]\w*$/.test(property.name)) continue;
      if (this.isDeprecated(property)) continue;
      const type = this.checker.getTypeOfSymbol(property);
      const signatures = type.getCallSignatures();
      const line = signatures.length > 0 ? this.method(property.name, signatures, isStatic) : this.property(property, type, isStatic, self);
      if (line) lines.push("    " + line);
    }
    return lines;
  }

  isDeprecated(symbol) { return symbol.getJsDocTags().some(t => t.name === "deprecated"); }

  property(property, type, isStatic, self) {
    const mapped = this.map(type);
    if (!mapped) return null;
    const modifiers = ts.getCombinedModifierFlags(property.valueDeclaration ?? property.declarations[0]);
    const isTaken = [self, "Wrap", "Handle"].includes(pascal(property.name));
    const name = pascal(property.name) + (isTaken ? "Value" : "");
    const canSet = !(modifiers & ts.ModifierFlags.Readonly) && mapped.isScalar;
    const get = mapped.read(`Handle.${mapped.isTask ? "GetAsync" : "Get"}("${property.name}")`);
    return `public ${isStatic ? "static " : ""}${mapped.type} ${name}` +
      (canSet ? ` { get => ${get}; set => Handle.Set("${property.name}", value); }` : ` => ${get};`);
  }

  method(name, signatures, isStatic) {
    // Overloads differ mostly in types Fibra doesn't have, so one is enough: the one with the most parameters that map.
    // Of equals the last wins, because it's the most general.
    const usable = signatures.map(s => ({ result: this.map(s.getReturnType()), parameters: this.parameters(s) }))
      .filter(s => s.result && s.parameters).reverse().sort((a, b) => b.parameters.length - a.parameters.length);
    if (usable.length === 0) return null;
    const { result, parameters } = usable[0];
    const list = parameters.map(p => `${p.type} ${p.name}${p.isOptional ? " = null" : ""}`).join(", ");
    const args = parameters.map(p => p.isOptional ? `, Js.Optional(${p.name})` : `, ${p.name}`).join("");
    const call = `Handle.${result.isTask ? "CallAsync" : "Call"}("${name}"${args})`;
    return `public ${isStatic ? "static " : ""}${result.type} ${pascal(name)}(${list}) => ${result.read(call)};`;
  }

  parameters(signature) {
    const result = [];
    for (const symbol of signature.getParameters()) {
      const declaration = symbol.valueDeclaration;
      if (declaration.dotDotDotToken && result.length === 0) return null; // useless without its arguments
      const isOptional = !!declaration.questionToken;
      const mapped = declaration.dotDotDotToken ? null : this.map(this.checker.getTypeOfSymbol(symbol), true);
      if (!mapped || mapped.isList) {
        if (isOptional || declaration.dotDotDotToken) break; // leave out the options this API can't express
        return null;
      }
      result.push({ name: escape(symbol.name), type: isOptional ? mapped.type.replace(/\??$/, "?") : mapped.type, isOptional });
    }
    return result;
  }

  /** A TypeScript type in C#: its name and how to convert what JavaScript returned. Null when there's no counterpart. */
  map(type, isParameter = false) {
    if (type.flags & ts.TypeFlags.Void) return { type: "void", read: call => call };
    const all = type.isUnion() ? type.types : [type];
    const parts = all.filter(t => !(t.flags & (ts.TypeFlags.Null | ts.TypeFlags.Undefined)));
    const isNullable = parts.length < all.length;
    const mapped = parts.map(t => this.mapOne(t)).filter(Boolean);
    // For a parameter like "boolean | Options", the part that maps will do.
    if (mapped.length < parts.length && !isParameter) return null;
    const first = mapped[0];
    if (!first || mapped.some(m => m.type !== first.type)) return null;
    return isNullable ? { ...first, type: first.type + "?", read: first.readNullable ?? first.read } : first;
  }

  mapOne(type) {
    if (type.flags & ts.TypeFlags.StringLike) return { type: "string", isScalar: true, read: v => `Js.String(${v})`, readNullable: v => `Js.NullableString(${v})` };
    if (type.flags & ts.TypeFlags.NumberLike) return { type: "double", isScalar: true, read: v => `Js.Number(${v})`, readNullable: v => `Js.NullableNumber(${v})` };
    if (type.flags & ts.TypeFlags.BooleanLike) return { type: "bool", isScalar: true, read: v => `Js.Bool(${v})`, readNullable: v => `Js.NullableBool(${v})` };
    if (type.flags & ts.TypeFlags.TypeParameter) {
      const constraint = this.checker.getBaseConstraintOfType(type);
      return constraint && constraint !== type ? this.mapOne(constraint) : null;
    }
    const name = type.symbol?.name;
    if (name === "Promise") return this.mapPromise(this.checker.getTypeArguments(type)[0]);
    if (listTypes.test(name) || name === "FileList") return this.mapList(name, type);
    if (!this.wrapped.has(name) && name !== "Node") return null;
    const wrapper = this.nameOf(name);
    return { type: wrapper, read: v => `Js.Wrap<${wrapper}>(${v})`, readNullable: v => `Js.NullableWrap<${wrapper}>(${v})` };
  }

  mapList(name, type) {
    const item = name === "FileList" ? { type: "File" } : this.mapOne(this.checker.getTypeArguments(type)[0]);
    if (item?.type === "string") return { type: "IReadOnlyList<string>", isList: true, read: v => `Js.Strings(${v})` };
    if (!item || item.isScalar || item.isList) return null;
    return { type: `IReadOnlyList<${item.type}>`, isList: true, read: v => `Js.List<${item.type}>(${v})` };
  }

  mapPromise(argument) {
    if (argument.flags & (ts.TypeFlags.Void | ts.TypeFlags.Undefined)) return { type: "Task", isTask: true, read: v => v };
    const mapped = this.map(argument);
    if (!mapped) return null;
    return { type: `Task<${mapped.type}>`, isTask: true, read: v => `Js.Then(${v}, result => ${mapped.read("result")})` };
  }
}
