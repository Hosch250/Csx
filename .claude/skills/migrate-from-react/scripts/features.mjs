// What to look for in the source. Each has a pattern, and says what to do about it.

/** Has no counterpart, or needs a new design. */
export const hard = [
  ["Class component", /class\s+\w+(<[^>]*>)?\s+extends\s+(React\.)?(Pure)?Component\b/g, "An error boundary becomes `<ErrorBoundary>`. Rewrite the others as functions with hooks."],
  ["Server rendering", /\b(renderToString|renderToPipeableStream|renderToReadableStream|hydrateRoot|getServerSideProps|getStaticProps)\b|^\s*["']use server["']/gm, "There's none. The page is empty until .NET has loaded."],
  ["Waiting for data with Suspense", /\b(useSuspense\w*|use\s*\(\s*\w*([Pp]romise|fetch)\w*)/g, "`<Suspense>` only waits for code. Load in an async effect, and keep \"loading\" in the state."],
  ["useImperativeHandle", /\buseImperativeHandle\b/g, "Doesn't exist. Prefer props. Otherwise take a `Ref<T>` parameter of your own type and set it in a layout effect."],
  ["useInsertionEffect", /\buseInsertionEffect\b/g, "Doesn't exist. It's for CSS-in-JS, which goes away."],
  ["Looking into children", /\b(cloneElement|isValidElement|Children\.(map|forEach|count|only|toArray))\b/g, "Elements can't be inspected or changed. Use a context, a prop with a function, or a list of data."],
  ["Routes with loaders or actions", /\b(useLoaderData|useActionData|useFetcher|useRouteLoaderData)\b/g, "Load in the page component, with an async effect."],
  ["Worker", /\bnew\s+(Shared)?Worker\s*\(/g, "Keep it as JavaScript, behind a wrapper."],
];

/** Has a counterpart that looks different. */
export const changed = [
  ["Route table", /<(Routes|Route|Outlet)\b|\b(createBrowserRouter|useRoutes)\b/g, "A `switch` over the address. Layout routes become components with children."],
  ["NavLink", /<NavLink\b/g, "`Link` sets `aria-current=\"page\"`, but only on exactly that address, not on pages below it."],
  ["Code splitting", /(?<!\.)\blazy\s*\(|\bimport\s*\(/g, "Each lazy part needs a project of its own. Start without, then split off the biggest group of pages: see Pages in the skill."],
  ["`&&` before markup", /&&\s*\(?\s*</g, "`condition ? <X/> : null`. A number or text on the left could show up as `0`: decide whether that was meant."],
  ["Index as key", /key=\{\s*(i|idx|index)\s*\}/g, "Works, but use an id if there is one."],
  ["Discriminated union", /\|\s*\{\s*(type|kind|status|state|tag)\s*:/g, "A C# `union` of records."],
  ["Change in place", /\.(push|splice|unshift|sort|reverse)\s*\(/g, "Fine on a local copy. In state, use immutable collections."],
  ["No clear type", /:\s*any\b|\bas\s+(any|unknown)\b|@ts-(ignore|expect-error)/g, "C# needs the real type. Look at the data."],
  ["Build-time variables", /\b(import\.meta\.env|process\.env)\b/g, "Constants, or a JSON file in `wwwroot` that the app loads at the start."],
  ["Imported picture or file", /from\s+["'][^"']+\.(svg|png|jpe?g|gif|webp|woff2?)(\?\w+)?["']/g, "Move the file to `wwwroot` and use its address. Turn SVGs that were components into components."],
  ["dangerouslySetInnerHTML", /dangerouslySetInnerHTML/g, "`dangerouslySetInnerHTML={new() { __html = html }}`, with a warning (CSX0202) to check."],
  ["Canvas", /\.getContext\s*\(/g, "No bindings. Through `Handle.Call`, or drawn by JavaScript if there's a lot of it."],
];

/** Hooks with the same name and meaning, apart from capitals. */
export const sameHooks = new Set(["useState", "useReducer", "useEffect", "useLayoutEffect", "useMemo", "useCallback", "useRef", "useId", "useContext", "useSyncExternalStore",
  "useTransition", "useDeferredValue", "useEffectEvent", "useOptimistic", "useActionState", "useFormStatus"]);
