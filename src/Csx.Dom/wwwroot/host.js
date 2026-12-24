// The browser side of Csx.Dom: applies commit buffers and sends events to .NET.
// The buffer format is defined in DomBuffer.cs; keep the two in step.

const CREATE_ELEMENT = 1, CREATE_TEXT = 2, SET_ATTRIBUTE = 3, SET_HANDLER = 4, APPEND = 5;

const utf8 = new TextDecoder();
const roots = [];               // { container, eventTypes }
const handlers = new WeakMap(); // DOM node -> { [event type]: handler id }
let dotnetDom;                  // the [JSExport] methods of Csx.Dom

/** Connects Csx.Dom to a created .NET runtime. Call it before runMain. */
export async function connect(runtime) {
  runtime.setModuleImports("csx-dom", { createRoot, commit, scheduleFlush });
  dotnetDom = (await runtime.getAssemblyExports("Csx.Dom")).Csx.Dom;
}

function createRoot(id, selector) {
  const container = document.querySelector(selector);
  if (!container) throw new Error(`CSX: no element matches "${selector}".`);
  roots[id] = { container, eventTypes: new Set() };
}

function scheduleFlush(rootId) {
  queueMicrotask(() => dotnetDom.Flush(rootId));
}

function commit(rootId, memory) {
  const bytes = memory.slice(); // copies out of WebAssembly memory
  const view = new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength);
  let position = 0;
  const int = () => { const value = view.getInt32(position, true); position += 4; return value; };
  const string = () => { const length = int(); return utf8.decode(bytes.subarray(position, position += length)); };

  const content = document.createDocumentFragment();
  const nodes = [content]; // id 0 is the container
  while (position < bytes.length) {
    const op = bytes[position++];
    const id = int();
    switch (op) {
      case CREATE_ELEMENT: nodes[id] = document.createElement(string()); break;
      case CREATE_TEXT: nodes[id] = document.createTextNode(string()); break;
      case SET_ATTRIBUTE: nodes[id].setAttribute(string(), string()); break;
      case SET_HANDLER: setHandler(rootId, nodes[id], string(), int()); break;
      case APPEND: nodes[id].appendChild(nodes[int()]); break;
      default: throw new Error(`CSX: unknown DOM operation ${op}.`);
    }
  }
  roots[rootId].container.replaceChildren(content);
}

function setHandler(rootId, node, type, handler) {
  if (!handlers.has(node)) handlers.set(node, {});
  handlers.get(node)[type] = handler;

  // One listener per event type, on the root.
  const { container, eventTypes } = roots[rootId];
  if (eventTypes.has(type)) return;
  eventTypes.add(type);
  container.addEventListener(type, event => {
    // Collect every handler on the way up before running any, because running them replaces the DOM.
    const ids = [];
    for (let n = event.target; n && n !== container; n = n.parentNode) {
      const id = handlers.get(n)?.[type];
      if (id !== undefined) ids.push(id);
    }
    if (ids.length) dotnetDom.Dispatch(rootId, ids, event);
  });
}
