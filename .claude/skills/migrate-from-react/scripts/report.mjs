// Says what it takes to move a React app to Fibra. It only reads files.
// Usage: node report.mjs <folder with package.json>. Needs Node 21 or newer.
import { existsSync, readdirSync, readFileSync } from "node:fs";
import { extname, join, relative, resolve } from "node:path";
import { changed, hard, sameHooks } from "./features.mjs";
import { advise, kinds } from "./packages.mjs";

const skippedFolders = new Set(["node_modules", "dist", "build", "out", "coverage", "public"]);
const placesShown = 5;

const root = resolve(process.argv[2] ?? ".");
if (!existsSync(join(root, "package.json"))) {
  console.error(`There's no package.json in ${root}.`);
  process.exit(1);
}

const manifest = JSON.parse(readFileSync(join(root, "package.json"), "utf8"));
const files = [...walk(root)].map(path => ({ path, name: relative(root, path).replaceAll("\\", "/") }));
const isTest = file => /\.(test|spec)\.[jt]sx?$|(^|\/)(__tests__|e2e|cypress)\//.test(file.name);
const isStory = file => /\.stories\.[jt]sx?$/.test(file.name);
const isConfig = file => /(^|\/)[\w.-]+\.config\.[cm]?[jt]s$|\.d\.ts$/.test(file.name);
const code = files.filter(file => /^\.[cm]?[jt]sx?$/.test(extname(file.name)) && !isStory(file) && !isConfig(file)).map(read);
const source = code.filter(file => !isTest(file));

console.log([size(), packages(), features("No counterpart", hard), features("Looks different", changed), hooks(), styles(), tests()].filter(Boolean).join("\n\n"));

function* walk(folder) {
  for (const entry of readdirSync(folder, { withFileTypes: true })) {
    if (entry.name.startsWith(".") || skippedFolders.has(entry.name)) continue;
    if (entry.isDirectory()) yield* walk(join(folder, entry.name));
    else yield join(folder, entry.name);
  }
}

/** Comments are blanked, so that they aren't counted, and the lines keep their numbers. A route such as "/*" isn't one. */
function read(file) {
  const text = readFileSync(file.path, "utf8");
  return { ...file, text: text.replace(/\/\*(?!["'`])[\s\S]*?\*\/|(?<=^|\s)\/\/.*$/gm, comment => comment.replace(/[^\n]/g, " ")) };
}

function size() {
  const lines = source.reduce((sum, file) => sum + file.text.split("\n").filter(line => line.trim()).length, 0);
  const withMarkup = source.filter(file => /\.[jt]sx$/.test(file.name)).length;
  const typed = source.filter(file => /\.[cm]?tsx?$/.test(file.name)).length;
  return section(`Migration report: ${manifest.name ?? root}`, [
    `- Source files: ${source.length}, with ${lines} lines. Files with markup: ${withMarkup}`,
    typed < source.length && `- Files in JavaScript: ${source.length - typed}. Their types must be worked out from the data and the callers.`,
    !existsSync(join(root, "node_modules")) && "- The packages aren't installed, so the report guesses which ones need React. `npm install` first makes it exact.",
    manifest.workspaces && "- This is a workspace. Run the report for each package in it.",
  ], "#");
}

function packages() {
  const found = Object.keys(manifest.dependencies ?? {}).map(name => advise(name, peersOf(name)));
  const styleTools = Object.keys(manifest.devDependencies ?? {}).map(name => advise(name, [])).filter(({ name, kind }) => kind === "replace" && /sass|less|stylus|tailwind|unocss/.test(name));
  return section("Packages", Object.entries(kinds).map(([kind, title]) => {
    const some = [...found, ...styleTools].filter(item => item.kind === kind);
    if (!some.length) return null;
    if (kind === "drop") return `**${title}:** ${some.map(item => item.name).join(", ")}\n`;
    return `**${title}**\n\n${byAdvice(some).join("\n")}\n`;
  }));
}

/** One line for all packages with the same advice. */
function byAdvice(items) {
  const groups = Object.groupBy(items, item => item.text);
  return Object.entries(groups).map(([text, group]) => `- ${group.map(({ name }) => `\`${name}\` (${importers(name)})`).join(", ")}: ${text}`);
}

/** What a package needs from the app. Null when it isn't installed. */
function peersOf(name) {
  try {
    const { peerDependencies = {}, dependencies = {} } = JSON.parse(readFileSync(join(root, "node_modules", name, "package.json"), "utf8"));
    return Object.keys({ ...peerDependencies, ...dependencies });
  } catch {
    return null;
  }
}

function importers(name) {
  const pattern = new RegExp(`["']${name.replace(/[.*+?^${}()|[\]\\/]/g, "\\$&")}(/[^"']*)?["']`);
  const count = source.filter(file => pattern.test(file.text)).length;
  return count === 1 ? "1 file" : `${count} files`;
}

function features(title, list) {
  return section(title, list.map(([name, pattern, advice]) => {
    const places = source.flatMap(file => [...file.text.matchAll(pattern)].map(match => `${file.name}:${lineOf(file.text, match)}`));
    if (!places.length) return null;
    const more = places.length > placesShown ? ` and ${places.length - placesShown} more` : "";
    return `- **${name}** (${places.length}): ${advice}\n  ${places.slice(0, placesShown).join(", ")}${more}`;
  }));
}

/** A match can start with spaces and line breaks. */
function lineOf(text, match) {
  return text.slice(0, match.index + match[0].search(/\S/)).split("\n").length;
}

function hooks() {
  const calls = new Map();
  for (const file of source)
    for (const [, name] of file.text.matchAll(/(?<!function\s+)\b(use[A-Z]\w*)\s*(?:<[^()]*>)?\(/g)) calls.set(name, (calls.get(name) ?? 0) + 1);
  const list = isSame => [...calls].filter(([name]) => sameHooks.has(name) === isSame).sort((a, b) => b[1] - a[1]).map(([name, count]) => `${name} (${count})`).join(", ");
  return section("Hooks", [list(true) && `- Fibra has them: ${list(true)}`, list(false) && `- From the app or a package: ${list(false)}`]);
}

function styles() {
  const count = pattern => files.filter(file => pattern.test(file.name)).length;
  const [modules, plain, other] = [count(/\.module\.css$/), count(/(?<!\.module)\.css$/), count(/\.(scss|sass|less|styl)$/)];
  const composing = files.filter(file => /\.module\.\w+$/.test(file.name) && /\bcomposes\s*:/.test(readFileSync(file.path, "utf8")));
  return section("Styles", [
    modules && `- ${modules} \`.module.css\`: move them next to the component, with its name`,
    plain && `- ${plain} other \`.css\`: copy them`,
    other && `- ${other} in Sass, Less or Stylus: convert them to CSS`,
    composing.length && `- \`composes\` doesn't exist. Use both classes in the markup: ${composing.map(file => file.name).join(", ")}`,
  ]);
}

function tests() {
  const count = code.filter(isTest).length;
  const all = Object.keys({ ...manifest.dependencies, ...manifest.devDependencies });
  const inBrowser = all.filter(name => /^(@playwright\/test|playwright|cypress|webdriverio|puppeteer)$/.test(name));
  return section("Tests", [
    count ? `- Test files: ${count}. Port them first` : "- None. Write down what the app does, or write tests for it, before changing anything.",
    all.includes("@testing-library/react") && "- React Testing Library: `Fibra.Testing` finds elements the same way",
    all.includes("msw") && "- `msw`: an `HttpMessageHandler` takes its place",
    inBrowser.length && `- ${inBrowser.join(", ")}: these drive a browser, so they can test the new app almost unchanged`,
  ]);
}

function section(title, lines, level = "##") {
  const some = lines.filter(Boolean);
  return some.length ? `${level} ${title}\n\n${some.join("\n").trimEnd()}` : null;
}
