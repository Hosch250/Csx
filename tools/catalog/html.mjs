// The intrinsic elements: Html.div(…), Html.DivProps and so on, from React's own typings.
import ts from "typescript";
import { className, escape, pascal } from "./csharp.mjs";

// Written by hand in Fibra.Html, or meaningless outside React.
const handWritten = new Set(["children", "dangerouslySetInnerHTML", "suppressContentEditableWarning", "suppressHydrationWarning",
  "style", "key", "ref", "defaultValue", "defaultChecked", "autoFocus", "action", "formAction"]);
const handWrittenOnControls = new Set(["value", "checked"]);
const skippedElements = new Set(["webview", "noindex"]);
const domEventNames = { onDoubleClick: "dblclick", onFocus: "focusin", onBlur: "focusout" };
// React's typings say MouseEvent, but browsers send a PointerEvent, which also knows a finger from a mouse.
const pointerEvents = new Set(["onClick", "onAuxClick", "onContextMenu"]);
// Which controls have a typed e.Target in onChange.
const controls = { input: "InputProps", select: "SelectProps", textarea: "TextareaProps" };

export function generateHtml({ checker, find }, { aliases }, output) {
  const members = name => find(name).declarations.find(ts.isInterfaceDeclaration).members
    .map(m => ({ name: m.name.text, type: m.type?.getText().replace(/\s+/g, " ") ?? "any" }));

  const events = eventsOf(members("DOMAttributes"));
  const { elements, classes } = elementsOf(checker, find);
  // Such as onClose, which only <dialog> has.
  const ownEvents = c => (c.interface && !["HtmlProps", "SvgProps"].includes(c.name) ? eventsOf(members(c.interface)) : [])
    .filter(own => !events.some(e => e.name === own.name));
  output.write("Events", "Fibra", eventLines(events, [...classes.values()].flatMap(ownEvents)));

  output.write("Elements", "Fibra", wrap("public static partial class Html", elements.map(elementLine)));
  const inherited = { HtmlProps: members("HTMLAttributes"), MediaProps: [...members("HTMLAttributes"), ...members("MediaHTMLAttributes")] };
  const ownMembers = c => (c.interface ? members(c.interface) : []).filter(m => !inherited[c.base]?.some(i => i.name === m.name));
  output.write("HtmlProps", "Fibra", wrap("public static partial class Html", [...classes.values()].filter(c => c.name !== "SvgProps")
    .flatMap(c => propsClass(c, ownMembers(c), aliases, ownEvents(c)))));
  output.write("SvgProps", "Fibra", wrap("public static partial class Html",
    propsClass(classes.get("SvgProps"), members("SVGAttributes"), aliases)));
}

const wrap = (declaration, lines) => [declaration, "{", ...lines.map(l => (l ? "    " + l : l)), "}"];

function eventsOf(attributes) {
  const names = new Set(attributes.map(a => a.name));
  return attributes.filter(a => a.name.startsWith("on")).map(({ name, type }) => {
    const base = name.replace(/Capture$/, "");
    const isCapture = base !== name && names.has(base);
    const react = /^(\w+)EventHandler</.exec(type)[1];
    const event = pointerEvents.has(base) ? "PointerEvent"
      : { React: "Event", Change: "ChangeEvent<Browser.HtmlElement>" }[react] ?? react + "Event";
    const domName = domEventNames[isCapture ? base : name] ?? (isCapture ? base : name).slice(2).toLowerCase();
    return { name, event, domName, isCapture };
  });
}

const eventProperty = e =>
  `public Handler<${e.event}>? ${e.name} { init => Listen("${e.domName}", value${e.isCapture ? ", capture: true" : ""}); }`;

function eventLines(events, ownEvents) {
  const holders = [...events, ...new Map(ownEvents.map(e => [e.name, e])).values()].map(e => `public static HandlerOverloads<${e.event}> ${e.name} => HandlerOverloads<${e.event}>.Instance;`);
  const properties = events.map(e => "    " + eventProperty(e));
  for (const [tag, props] of Object.entries(controls)) {
    const event = `ChangeEvent<Browser.${controlElement(props)}>`;
    holders.push(`/// <summary>What onChange lowers to on an ${tag} element.</summary>`,
      `public static HandlerOverloads<${event}> ${tag}OnChange => HandlerOverloads<${event}>.Instance;`);
  }
  return wrap("public static partial class Html", [
    "// An event attribute lowers to a call on one of these: onClick={x} becomes onClick = Html.onClick.Of(x).", ...holders, "",
    "public abstract partial class ElementProps", "{", ...properties, "}"]);
}

const controlElement = props => "Html" + props.replace("Props", "").replace("Textarea", "TextArea") + "Element";

function elementsOf(checker, find) {
  const jsx = checker.getExportsOfModule(find("JSX")).find(s => s.name === "IntrinsicElements");
  const classes = new Map([["HtmlProps", { name: "HtmlProps", base: "ElementProps", interface: "HTMLAttributes", dom: "HtmlElement" }]]);
  const elements = [];
  for (const property of checker.getPropertiesOfType(checker.getDeclaredTypeOfSymbol(jsx))) {
    const type = property.valueDeclaration.type.getText();
    if (skippedElements.has(property.name)) continue;
    const dom = /(HTML|SVG)\w*Element(?=>)/.exec(type)[0].replace(/Table(Data|Header)CellElement/, "TableCellElement");
    const added = dom.startsWith("SVG")
      ? { name: "SvgProps", base: "ElementProps", interface: "SVGAttributes", dom: "SvgElement" }
      : htmlClass(/React\.(\w*HTMLAttributes)</.exec(type)[1], dom, find);
    if (added.base === "MediaProps")
      classes.set("MediaProps", { name: "MediaProps", base: "HtmlProps", interface: "MediaHTMLAttributes", isAbstract: true });
    if (!classes.has(added.name)) classes.set(added.name, added);
    elements.push({ tag: property.name, props: added.name });
  }
  return { elements, classes };
}

function htmlClass(attributes, dom, find) {
  const domClass = className(dom);
  if (attributes === "HTMLAttributes") {
    if (dom === "HTMLElement") return { name: "HtmlProps" };
    return { name: domClass.slice(4, -"Element".length) + "Props", base: "HtmlProps", dom: domClass };
  }
  const base = find(attributes).declarations[0].heritageClauses[0].getText().includes("Media") ? "MediaProps" : "HtmlProps";
  // "HtmlHTMLAttributes" would clash with the attributes that every element shares.
  const name = attributes === "HtmlHTMLAttributes" ? "HtmlRootProps" : attributes.replace("HTMLAttributes", "Props");
  return { name, base, interface: attributes, dom: domClass };
}

const elementLine = ({ tag, props }) =>
  `public static Element ${escape(tag)}(${props}? props, params Node?[] children) => Create("${tag}", props, children);`;

function propsClass({ name, base, dom, isAbstract }, members, aliases, events = []) {
  const kind = isAbstract ? "abstract " : name === "HtmlProps" ? "" : "sealed ";
  const isSvg = name === "SvgProps";
  const isControl = Object.values(controls).includes(name);
  const lines = members.filter(m => !handWritten.has(m.name) && !(isControl && handWrittenOnControls.has(m.name)) && !m.name.startsWith("on")
    && !m.name.startsWith("aria-")).map(m => attributeLine(m, isSvg, aliases));
  lines.push(...events.map(eventProperty));
  if (dom) {
    const isNew = base === "ElementProps" ? "" : "new ";
    lines.push(`public ${isNew}IRefTarget<Browser.${dom}>? @ref { init => Reference(value); }`,
      `/// <summary>What the attribute lowers to: ref={x} becomes @ref = Html.${name}.Ref.Of(x).</summary>`,
      `public ${isNew}static RefOverloads<Browser.${dom}> Ref => RefOverloads<Browser.${dom}>.Instance;`);
  }
  if (isControl)
    lines.push(`public new Handler<ChangeEvent<Browser.${controlElement(name)}>>? onChange { init => Listen("change", value); }`);
  return [`public ${kind}partial class ${name} : ${base}`, "{", ...lines.map(l => "    " + l), "}", ""];
}

function attributeLine({ name, type }, isSvg, aliases) {
  const domName = aliases.get(name) ?? (name === "className" ? "class" : isSvg && name !== "tabIndex" ? name : name.toLowerCase());
  const [csharp, method] = attributeType(type);
  return `public ${csharp}? ${escape(name)} { init => ${method}("${domName}", value); }`;
}

/** The C# type of an attribute, and the ElementProps method that records it. */
function attributeType(type) {
  const parts = type.split("|").map(p => p.trim()).filter(p => p && p !== "undefined");
  const has = part => parts.includes(part);
  if (parts.length === 1 && has("boolean")) return ["bool", "Flag"];
  if (parts.length === 1 && has("Booleanish")) return ["bool", "Word"];
  if (has("Booleanish")) return ["BoolOrString", "Word"];
  if (has("boolean") || type === "any") return ["BoolOrString", "Flag"];
  if (has("number")) return parts.length === 1 ? ["double", "Attribute"] : ["StringOrNumber", "Attribute"];
  return ["string", "Attribute"];
}
