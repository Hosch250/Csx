// The browser side of Fibra.Dom: connects it to a .NET runtime and keeps the page's roots.

import { browserImports } from "./browser.js";
import { applyCommit } from "./commit.js";
import { listen } from "./events.js";

const roots = [];
let dotnetDom; // the [JSExport] methods of Fibra.Dom

// The browser handles input and paints between messages. Timers would do that too, but they wait for 4 ms each.
const transitionChannel = new MessageChannel();
const waitingTransitions = [];
transitionChannel.port1.onmessage = () => dotnetDom.ContinueTransition(waitingTransitions.shift());

/** Connects Fibra.Dom to a created .NET runtime. Call it before runMain. */
export async function connect(runtime) {
  runtime.setModuleImports("fibra-browser", browserImports);
  runtime.setModuleImports("fibra-dom", {
    createRoot: (id, selector) => { roots[id] = new Root(id, selector); },
    commit: (root, memory) => roots[root].commit(memory.slice()), // copies out of WebAssembly memory
    scheduleFlush: root => queueMicrotask(() => dotnetDom.Flush(root)),
    // A task queued just before a frame runs right after that frame is painted. In a hidden tab there are no frames.
    scheduleEffects(root) {
      const run = () => setTimeout(() => dotnetDom.Flush(root));
      if (document.hidden) run();
      else requestAnimationFrame(run);
    },
    scheduleTransition(root) {
      waitingTransitions.push(root);
      transitionChannel.port2.postMessage(null);
    },
    registerContainer: (root, id, element) => { roots[root].nodes.set(id, element); },
    getNode: (root, id) => roots[root].nodes.get(id),
    getId: (root, element) => roots[root].ids.get(element) ?? 0,
    loadAssembly: async name => {
      // Blazor's lazy loading uses it too. It returns false when the assembly was already loaded.
      await runtime.INTERNAL.loadLazyAssembly(name + ".wasm");
    },
  });
  dotnetDom = (await runtime.getAssemblyExports("Fibra.Dom")).Fibra.Dom;
  dotnetDom.Start(navigator.language, runtime.getConfig().applicationEnvironment);
}

class Root {
  nodes = new Map(); // id -> DOM node; 0 is the container
  ids = new WeakMap(); // DOM node -> id, without the containers
  isCommitting = false;
  focusIds = [];

  constructor(id, selector) {
    this.id = id;
    const container = document.querySelector(selector);
    if (!container) throw new Error(`Fibra: no element matches "${selector}".`);
    container.replaceChildren();
    this.nodes.set(0, container);
  }

  add(id, node) {
    this.nodes.set(id, node);
    this.ids.set(node, id);
  }

  commit(bytes) {
    // Removing a focused element or changing a value raises events that the user didn't cause.
    this.isCommitting = true;
    try { applyCommit(this, bytes); }
    finally { this.isCommitting = false; }
    for (const id of this.focusIds.splice(0)) this.nodes.get(id)?.focus();
  }

  focusLater(id) { this.focusIds.push(id); }
  listen(container, type) { listen(this, container, type); }

  /** The id of the closest element that this root rendered, or 0. */
  idOf(node) {
    for (; node; node = node.parentNode) {
      const id = this.ids.get(node);
      if (id && node.nodeType === Node.ELEMENT_NODE) return id;
    }
    return 0;
  }

  dispatch(id, type, event) {
    if (!this.isCommitting) dotnetDom.Dispatch(this.id, id, type, event);
  }

  dispatchEnterLeave(kind, from, to, event) {
    if (!this.isCommitting && from !== to) dotnetDom.DispatchEnterLeave(this.id, kind, from, to, event);
  }
}
