// The JavaScript side of Fibra.Browser: generic access to objects. See JsRuntime.cs.

const listeners = new Map();
let lastListener = 0;

// .NET would copy an array. As a plain object it stays one reference, with a length and indexes.
const wrap = value => (Array.isArray(value) ? Object.assign({ length: value.length }, value) : value);

export const browserImports = {
  global: name => globalThis[name],
  get: (object, property) => wrap(object[property]),
  set: (object, property, value) => { object[property] = value; },
  call: (object, method, args) => wrap(object[method](...args)),
  callAsync: async (object, method, args) => wrap(await object[method](...args)),

  listen(target, type, listener) {
    target.addEventListener(type, listener);
    listeners.set(++lastListener, () => target.removeEventListener(type, listener));
    return lastListener;
  },
  unlisten(id) {
    listeners.get(id)?.();
    listeners.delete(id);
  },

  schedule: (name, callback, milliseconds) =>
    // The callback takes no arguments, and the browser would pass some.
    name === "requestAnimationFrame" ? requestAnimationFrame(() => callback()) : globalThis[name](() => callback(), milliseconds),
  cancel(name, id) {
    if (name === "requestAnimationFrame") cancelAnimationFrame(id);
    else clearTimeout(id); // for intervals too
  },

  createObserver: (type, callback, threshold) => new globalThis[type](entries => callback(wrap(entries)), { threshold }),
  readBytes: async blob => ({ bytes: new Uint8Array(await blob.arrayBuffer()) }),
  createFormData: (form, submitter) => new FormData(form, submitter),
};
