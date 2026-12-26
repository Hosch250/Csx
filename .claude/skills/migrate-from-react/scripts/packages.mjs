// What to do with the npm packages that React apps often use. The first match counts.

/** The kinds of advice, in the order of the report. */
export const kinds = {
  blocks: "Decide first: no counterpart",
  javascript: "Can stay JavaScript, behind a wrapper",
  replace: "Replace",
  drop: "Not needed",
  unknown: "Look up",
};

const ui = "A library of React components. Write your own for the parts that the app uses. HTML's own `<dialog>` and `<details>` cover some.";
const wrapper = "Doesn't need React. Keep it, and call it from an effect: see \"JavaScript libraries\" in the skill.";
const styles = "Move the styles to `.module.css` files. Values that change while the app runs go into `style` or CSS variables.";
const store = "`UseReducer` or `UseState` in a provider component, with a context. For a store outside of the components, `UseSyncExternalStore`.";
const fetching = "A hook of your own with an async `UseEffect` covers loading, errors and cancelling. Caching, retries and refetching must be written: check which of them the app relies on.";
const dates = "`DateOnly`, `DateTimeOffset` and `TimeSpan`, or NodaTime.";

const advice = [
  [/^(react|react-dom|scheduler)$/, "drop", "Fibra."],
  [/^(next|@remix-run\/.*|gatsby|@react-router\/(dev|node|serve)|astro|expo|react-native.*)$/, "blocks", "A framework that renders on a server or on phones. Fibra only renders in the browser. Its pages, loaders and server functions need a new design, for example with an ASP.NET Core API."],

  [/devtools|^(prop-types|tslib|core-js|regenerator-runtime|react-is|use-sync-external-store|web-vitals|react-scripts|vite|webpack|typescript|@types\/.*|@babel\/.*|babel-.*|@vitejs\/.*|.*eslint.*|prettier.*)$/, "drop", "Fibra and .NET cover it."],
  [/^(lucide-react|react-icons|@heroicons\/.*|@radix-ui\/react-icons|@mui\/icons-material|@fortawesome\/.*|@tabler\/icons-react|@phosphor-icons\/.*)$/, "replace", "Copy the SVGs that the app uses into components."],

  [/^(@mui\/.*|@material-ui\/.*|antd|@chakra-ui\/.*|@mantine\/.*|@fluentui\/.*|@radix-ui\/.*|radix-ui|@headlessui\/react|react-bootstrap|@nextui-org\/.*|@heroui\/.*|primereact|semantic-ui-react|@blueprintjs\/.*|react-aria.*|@react-aria\/.*|@base-ui.*|@ariakit\/.*)$/, "blocks", ui],
  [/^(recharts|@visx\/.*|victory|@nivo\/.*|react-chartjs-2|react-leaflet|react-map-gl|@react-three\/.*|ag-grid-react|react-select|react-datepicker|@dnd-kit\/.*|react-dnd.*|react-beautiful-dnd|@tiptap\/react|slate-react|draft-js|@monaco-editor\/react)$/, "blocks", "React components around something complicated. Look for a library without React underneath, such as Chart.js, Leaflet or Monaco, and use that through a wrapper. Otherwise write it yourself."],
  [/^(@tanstack\/react-query|react-query|swr|@apollo\/client|urql|@trpc\/.*|@reduxjs\/toolkit\/query|relay-runtime|react-relay)$/, "replace", fetching],
  [/^(framer-motion|motion|react-spring|@react-spring\/.*|react-transition-group)$/, "replace", "CSS transitions and animations. Elements that animate while they disappear must stay rendered until `onTransitionEnd`."],
  [/^(@tanstack\/react-(table|virtual)|react-window|react-virtualized|react-virtuoso)$/, "replace", "Sorting, filtering and grouping are LINQ. Showing only the visible rows must be written: a scroll position in state, and spacers."],

  [/^(chart\.js|leaflet|mapbox-gl|maplibre-gl|monaco-editor|codemirror|@codemirror\/.*|three|d3|echarts|ag-grid-community|quill|prosemirror-.*|@tiptap\/core|pdfjs-dist|highlight\.js|prismjs|mermaid|katex|dompurify|html2canvas|xterm|@xterm\/.*|video\.js|hls\.js)$/, "javascript", wrapper],

  [/^(react-router|react-router-dom|@tanstack\/react-router|wouter)$/, "replace", "`Fibra.Router`: see \"Pages\" in the skill."],
  [/^(redux|react-redux|@reduxjs\/toolkit|redux-.*|reselect|zustand|jotai|recoil|valtio|mobx.*|xstate|@xstate\/.*)$/, "replace", store],
  [/^(react-hook-form|formik|@tanstack\/react-form|react-final-form|@hookform\/.*)$/, "replace", "Uncontrolled inputs and `<form action={…}>` with `FormData`, or `UseState` with a record. Validation is C#."],
  [/^(zod|yup|joi|valibot|superstruct|ajv|io-ts)$/, "replace", "Types come from C# records and `System.Text.Json`. Rules are C#."],
  [/^(styled-components|@emotion\/.*|@stitches\/.*|styled-jsx|jss|react-jss|@vanilla-extract\/.*|goober)$/, "replace", styles],
  [/^(sass|sass-embedded|node-sass|less|stylus)$/, "replace", "Fibra reads plain CSS. Browsers support nesting and variables. Convert the files once with the preprocessor, or rewrite the few parts that use more."],
  [/^(tailwindcss|@tailwindcss\/.*|unocss)$/, "replace", "Classes in `className` work. Run its command line tool as a build step of its own, and let it scan `.csxm` files. Nobody has tried it with Fibra yet."],
  [/^(clsx|classnames|tailwind-merge|class-variance-authority)$/, "replace", "A small method that joins the names that aren't null."],
  [/^(axios|ky|got|superagent|cross-fetch|isomorphic-fetch|whatwg-fetch)$/, "replace", "`HttpClient`. Interceptors become a `DelegatingHandler`."],
  [/^(date-fns.*|dayjs|moment.*|luxon|@date-io\/.*)$/, "replace", dates],
  [/^(lodash.*|ramda|underscore|remeda|radash)$/, "replace", "LINQ and collection methods. `debounce` is an effect with `Window.SetTimeout`."],
  [/^(immer|use-immer|immutable)$/, "replace", "Records with `with`, and `System.Collections.Immutable`."],
  [/^(uuid|nanoid)$/, "replace", "`Guid.NewGuid()`."],
  [/^(i18next.*|react-i18next|react-intl|@formatjs\/.*|@lingui\/.*)$/, "replace", "Texts in a dictionary for each language, behind a context. .NET formats numbers and dates, and `Fibra.Culture.Set` switches the language."],
  [/^@microsoft\/signalr$/, "replace", "The NuGet package `Microsoft.AspNetCore.SignalR.Client`. A published app needs its JSON types: `.AddJsonProtocol(json => json.PayloadSerializerOptions.TypeInfoResolver = AppJson.Default)`, with a `JsonSerializerContext`."],
  [/^(react-markdown|marked|markdown-it|remark.*|rehype.*)$/, "replace", "Markdig makes HTML, for `dangerouslySetInnerHTML`. It must be sanitized if users wrote it."],
  [/^(react-error-boundary)$/, "replace", "The built-in `<ErrorBoundary>`."],
  [/^(react-helmet.*)$/, "replace", "An effect that sets `Document.Title`."],
];

/** Advice about one package: { name, kind, text }. Its peers are only known when it's installed; otherwise the name must do. */
export function advise(name, peers) {
  const needsReact = peers ? peers.includes("react") : /(^|[-/@])react(-|$)/.test(name);
  const known = advice.find(([pattern]) => pattern.test(name));
  if (known) return { name, kind: known[1], text: known[2] };
  if (needsReact) return { name, kind: "blocks", text: "It needs React, so it can't be used. See how much of it the app uses, and write that yourself." };
  return { name, kind: "unknown", text: "Find out what it does. For plain logic, look for .NET or a NuGet package. If it works on the page, it can stay behind a wrapper." };
}
