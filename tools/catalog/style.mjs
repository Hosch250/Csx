// The Style class, from csstype, which is also where React's CSSProperties comes from.
import { escape } from "./csharp.mjs";

export function generateStyle({ checker, find }, { unitless }, output) {
  const names = new Set();
  // Vendor-prefixed and SVG-only names work too, through the indexer.
  for (const group of ["StandardLonghandProperties", "StandardShorthandProperties", "SvgProperties"])
    for (const property of checker.getPropertiesOfType(checker.getDeclaredTypeOfSymbol(find(group)))) names.add(property.name);

  const isUnitless = new Set(unitless);
  const lines = [...names].sort().map(name => {
    const cssName = name.replace(/[A-Z]/g, c => "-" + c.toLowerCase());
    return `    public StringOrNumber? ${escape(name)} { init => Set("${cssName}", value${isUnitless.has(name) ? ", unit: \"\"" : ""}); }`;
  });
  output.write("Style", "Fibra", ["public sealed partial class Style", "{", ...lines, "}"]);
}
