// Listens on a root's containers and tells .NET which element an event happened on.

// Browsers don't let these bubble, so the container listens in the capture phase.
const NOT_BUBBLING = new Set(["scroll", "scrollend", "load", "error", "abort", "cancel", "close", "toggle", "beforetoggle", "invalid",
  "canplay", "canplaythrough", "durationchange", "emptied", "encrypted", "ended", "loadeddata", "loadedmetadata", "loadstart", "pause",
  "play", "playing", "progress", "ratechange", "resize", "seeked", "seeking", "stalled", "suspend", "timeupdate", "volumechange", "waiting"]);
const PASSIVE = new Set(["touchstart", "touchmove", "wheel"]); // as in React
const TEXTLESS_INPUTS = new Set(["checkbox", "radio", "file"]);

const handledBy = Symbol("fibra.handledBy");

/** Adds the browser listeners behind one of React's event types. */
export function listen(root, container, type) {
  const add = (nativeType, handler, options = {}) =>
    container.addEventListener(nativeType, event => { if (claim(root, type, event)) handler(event); }, options);

  if (type === "change") {
    // React's onChange: every keystroke for text, and the browser's own change event for the rest.
    add("input", event => { if (changesByKeystroke(event.target)) dispatch(root, type, event); });
    add("change", event => { if (!changesByKeystroke(event.target)) dispatch(root, type, event); });
    return;
  }
  const [, kind] = /^(mouse|pointer)(?:enter|leave)$/.exec(type) ?? [];
  if (kind) {
    // One listener gives both, so the second of the pair has nothing to add.
    if (container[handledBy]?.has(kind + root.id)) return;
    (container[handledBy] ??= new Set()).add(kind + root.id);
    add(kind + "out", event => root.dispatchEnterLeave(kind, root.idOf(event.target), root.idOf(event.relatedTarget), event));
    // Coming in from outside the root, there's no "out" event to go by.
    add(kind + "over", event => { if (!root.idOf(event.relatedTarget)) root.dispatchEnterLeave(kind, 0, root.idOf(event.target), event); });
    return;
  }
  add(type, event => dispatch(root, type, event), { capture: NOT_BUBBLING.has(type), passive: PASSIVE.has(type) });
}

function dispatch(root, type, event) {
  const id = root.idOf(event.target);
  if (id) root.dispatch(id, type, event);
}

/** False when another container of the same root, inside this one, already handled the event. */
function claim(root, type, event) {
  const key = `${root.id}:${type}:${event.type}`;
  const keys = event[handledBy] ??= new Set();
  if (keys.has(key)) return false;
  keys.add(key);
  return true;
}

const changesByKeystroke = node =>
  node.localName === "textarea" || (node.localName === "input" && !TEXTLESS_INPUTS.has(node.type));
