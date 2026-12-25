// Applies the DOM operations of a commit. The format is defined in DomBuffer.cs; keep the two in step.

const utf8 = new TextDecoder();
const SVG = "http://www.w3.org/2000/svg";
const NAMESPACES = { xlink: "http://www.w3.org/1999/xlink", xml: "http://www.w3.org/XML/1998/namespace" };
const hidden = new WeakMap(); // hidden node -> what to restore

/** Decodes a buffer: one operation number and node id at a time, each followed by its own arguments. */
class Reader {
  constructor(bytes) {
    this.bytes = bytes;
    this.view = new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength);
    this.position = 0;
  }
  get isDone() { return this.position >= this.bytes.length; }
  byte() { return this.bytes[this.position++]; }
  int() { this.position += 4; return this.view.getInt32(this.position - 4, true); }
  string() {
    const length = this.int();
    this.position += length;
    return utf8.decode(this.bytes.subarray(this.position - length, this.position));
  }
  strings() { return Array.from({ length: this.int() }, () => this.string()); }
}

// Indexed by operation number, in the order of DomBuffer.Op. Each gets (root, id, reader).
const operations = [
  null,
  /* CreateElement */ (root, id, r) => root.add(id, document.createElement(r.string())),
  /* CreateSvgElement */ (root, id, r) => root.add(id, document.createElementNS(SVG, r.string())),
  /* CreateText */ (root, id, r) => root.add(id, document.createTextNode(r.string())),
  /* SetText */ (root, id, r) => setText(root.nodes.get(id), r.string()),
  /* SetAttribute */ (root, id, r) => setAttribute(root.nodes.get(id), r.string(), r.string()),
  /* RemoveAttribute */ (root, id, r) => removeAttribute(root.nodes.get(id), r.string()),
  /* SetStyle */ (root, id, r) => root.nodes.get(id).style.setProperty(r.string(), r.string()),
  /* SetHtml */ (root, id, r) => { root.nodes.get(id).innerHTML = r.string(); },
  /* SetValue */ (root, id, r) => setValue(root.nodes.get(id), r.string()),
  /* SetDefaultValue */ (root, id, r) => setDefault(root.nodes.get(id), "value", "defaultValue", r.string(), r.int()),
  /* SetChecked */ (root, id, r) => { root.nodes.get(id).checked = r.int() === 1; },
  /* SetDefaultChecked */ (root, id, r) => setDefault(root.nodes.get(id), "checked", "defaultChecked", r.int() === 1, r.int()),
  /* SetSelected */ (root, id, r) => setSelected(root.nodes.get(id), r.strings()),
  /* Insert */ (root, id, r) => root.nodes.get(id).insertBefore(root.nodes.get(r.int()), root.nodes.get(r.int() || -1) ?? null),
  /* Remove */ (root, id) => root.nodes.get(id).remove(),
  /* Forget */ (root, id) => root.nodes.delete(id),
  /* Hide */ (root, id) => hide(root.nodes.get(id)),
  /* Show */ (root, id) => show(root.nodes.get(id)),
  /* Listen */ (root, id, r) => root.listen(root.nodes.get(id), r.string()),
  /* Focus */ (root, id) => root.focusLater(id),
  /* SetDefaultSelected */ (root, id, r) => setDefaultSelected(root.nodes.get(id), r.strings(), r.int()),
  // Not node.reset(), because a field can be called "reset".
  /* ResetForm */ (root, id) => HTMLFormElement.prototype.reset.call(root.nodes.get(id)),
];

export function applyCommit(root, bytes) {
  const reader = new Reader(bytes);
  while (!reader.isDone) operations[reader.byte()](root, reader.int(), reader);
}

function setText(node, text) {
  if (hidden.has(node)) hidden.set(node, text);
  else node.nodeValue = text;
}

function setAttribute(node, name, value) {
  const namespace = NAMESPACES[name.split(":")[0]];
  if (namespace) node.setAttributeNS(namespace, name, value);
  else node.setAttribute(name, value);
  // The attribute is only the default for this one.
  if (name === "muted") node.muted = true;
}

function removeAttribute(node, name) {
  node.removeAttribute(name);
  if (name === "muted") node.muted = false;
}

function setValue(node, value) {
  // Writing an equal value would move the cursor. "1." and "1" are equal in a number input.
  if (node.value === value) return;
  if (node.type === "number" && node.value !== "" && Number(node.value) === Number(value)) return;
  node.value = value;
}

/** Until the user changes a control, the browser shows its default. When "shows" is 0, it has to keep what it has. */
function setDefault(node, property, defaultProperty, value, shows) {
  const shown = node[property];
  node[defaultProperty] = value;
  if (!shows && node[property] !== shown) node[property] = shown;
}

function setDefaultSelected(select, values, shows) {
  const shown = Array.from(select.selectedOptions, option => option.value);
  for (const option of select.options) option.defaultSelected = values.includes(option.value);
  setSelected(select, shows ? values : shown);
}

function setSelected(select, values) {
  for (const option of select.options) {
    const selected = values.includes(option.value);
    if (option.selected !== selected) option.selected = selected;
  }
}

function hide(node) {
  if (node.nodeType === Node.TEXT_NODE) {
    hidden.set(node, node.nodeValue);
    node.nodeValue = "";
  } else {
    hidden.set(node, [node.style.getPropertyValue("display"), node.style.getPropertyPriority("display")]);
    node.style.setProperty("display", "none", "important");
  }
}

function show(node) {
  if (!hidden.has(node)) return;
  const before = hidden.get(node);
  hidden.delete(node);
  if (node.nodeType === Node.TEXT_NODE) node.nodeValue = before;
  else node.style.setProperty("display", ...before);
}
