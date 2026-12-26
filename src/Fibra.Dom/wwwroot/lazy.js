// Loads what [Lazy] components need: their assembly, the assemblies that only they use, and their styles.

/** Returns a function that loads the files for an assembly, by its name. After a failure, it can be called again. */
export function createLazyLoader(runtime) {
  const config = runtime.getConfig();
  const loads = new Map(); // file -> promise. Two assemblies can need the same file.

  // Blazor's lazy loading uses loadLazyAssembly too. It returns false when the assembly was already loaded.
  function load(file) {
    if (!loads.has(file)) {
      const loading = file.endsWith(".css") ? loadStyles(file) : runtime.INTERNAL.loadLazyAssembly(file);
      loads.set(file, loading);
      loading.catch(() => loads.delete(file));
    }
    return loads.get(file);
  }

  return async name => {
    // Fibra.Lazy.targets writes the list.
    const files = config.environmentVariables?.["FIBRA_LAZY_" + name];
    // Publishing splits these off the app (spec 5.11). Without a list it didn't, so their code is there already.
    if (!files && name.startsWith("lazy.")) return;
    await Promise.all((files ?? name + ".wasm").split("|").map(load));
  };
}

function loadStyles(address) {
  return new Promise((resolve, reject) => {
    const link = document.createElement("link");
    link.rel = "stylesheet";
    link.href = address; // relative to the page's base address, like the app's own styles
    link.onload = () => resolve();
    link.onerror = () => {
      link.remove();
      reject(new Error(`The styles ${address} couldn't be loaded.`));
    };
    document.head.append(link);
  });
}
