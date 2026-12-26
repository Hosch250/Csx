// The JavaScript side of Fibra.Browser: generic access to objects. See JsRuntime.cs.

const listeners = new Map();
let lastListener = 0;

// .NET would copy an array. As a plain object it stays one reference, with a length and indexes.
const wrap = value => (Array.isArray(value) ? Object.assign({ length: value.length }, value) : value);

// .NET can't pass undefined, so it passes this object instead.
const undefinedMarker = {};
const unmark = value => (value === undefinedMarker ? undefined : value);

export const browserImports = {
  getUndefinedMarker: () => undefinedMarker,
  global: name => globalThis[name],
  get: (object, property) => wrap(object[property]),
  getAsync: async (object, property) => wrap(await object[property]),
  set: (object, property, value) => { object[property] = unmark(value); },
  call: (object, method, args) => wrap(object[method](...args.map(unmark))),
  callAsync: async (object, method, args) => wrap(await object[method](...args.map(unmark))),

  create: (type, args) => new (type.split(".").reduce((parent, name) => parent[name], globalThis))(...args.map(unmark)),

  listen(target, type, listener, capture, once, passive) {
    const id = ++lastListener;
    const run = once ? event => { listeners.delete(id); listener(event); } : listener;
    // Undefined leaves the default to the browser, but null would mean false.
    target.addEventListener(type, run, { capture, once, passive: passive ?? undefined });
    listeners.set(id, () => target.removeEventListener(type, run, capture));
    return id;
  },
  unlisten(id) {
    listeners.get(id)?.();
    listeners.delete(id);
  },

  // The callback takes no arguments, and the browser could pass some.
  schedule: (name, callback, milliseconds) => globalThis[name](() => callback(), milliseconds),
  requestFrame: callback => requestAnimationFrame(callback),
  cancel(name, id) {
    if (name === "requestAnimationFrame") cancelAnimationFrame(id);
    else clearTimeout(id); // for intervals too
  },

  createObserver: (type, callback, threshold) => new globalThis[type](entries => callback(wrap(entries)), { threshold }),
  readBytes: async blob => ({ bytes: new Uint8Array(await blob.arrayBuffer()) }),
  createFormData: (form, submitter) => new FormData(form, submitter),
};
