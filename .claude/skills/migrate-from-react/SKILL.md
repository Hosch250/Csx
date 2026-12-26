---
name: migrate-from-react
description: Move an existing React app or component (JSX or TSX) to Fibra, which is React-style components in C#. Use when asked to port, migrate, convert or rewrite React code to Fibra or CSX, or whether an app can be moved and what it would take.
---

# Moving a React app to Fibra

You rewrite the app piece by piece, and its tests say whether each piece still works. Most markup, hooks and events carry over almost line by line. The work is in the npm packages, the types, and small differences between JavaScript and C#.

**Load the `fibra` skill too.** It has the syntax. This page has only what matters when you come from React.

## 1. Report before you start

```
node <this skill's folder>/scripts/report.mjs <folder with package.json>
```

It lists the packages, features, hooks, styles and tests, with advice for each. It finds things by their names, so read the app too: its entry point, routes, contexts and biggest files.

Then tell the user, in a few lines:

- what has no counterpart, and what you suggest for each
- what gets worse: the first visit downloads .NET (about 1.8 MB), there's no server rendering, and no hot reload
- how you'd split up the work

**Ask before you go on if something under "Decide first" is central to the app**, such as a component library on every page. Not migrating can be the right answer. If the user only asked whether it's possible, stop here.

## 2. Set up

Leave the React app as it is, and put the new one in a folder next to it. You'll compare them until the end.

- `dotnet new fibra -n Shop` makes the app. Fibra isn't on nuget.org yet: "Projects and packages" in the [guide](https://github.com/Hosch250/Fibra/blob/main/docs/guide.md) says how to build the packages and the template.
- Add a test project that references the app, `Fibra.Sdk`, `Fibra.Testing`, xUnit and `Microsoft.NET.Test.Sdk`. Add `<Using Include="Xunit" />` to it, and `<InternalsVisibleTo Include="Shop.Tests" />` to the app.
- Keep the folders and names, so that people find their way. The namespace follows the folder, and there are no `index.ts` files.
- For a path alias or a barrel file, write a `using`.

The API: `new HttpClient { BaseAddress = new(Window.Location.Origin) }` in `Program.cs`, passed down as a prop or through a context. There's no proxy like Vite's. In development, either allow the app's address with CORS on the server, or let an ASP.NET Core server host the app, as "A new project" in the `fibra` skill describes.

## 3. Order of work

1. **Types and plain logic:** API types, reducers, formatting. No markup yet, so this is ordinary C#.
2. **Tests**, for the first page. Port them before the page.
3. **Components**, from the smallest up: shared ones, contexts, then page after page.
4. **Styles**, along with their components.

Build after every few files. The compiler finds wrong attributes and types, and the analyzers find missing deps and keys. Those errors are your to-do list, so don't silence them. Finish one page, with its tests, before the next.

**Keep the behavior, and don't improve things on the way.** When the old app has a bug, tell the user and let them choose. Never change a ported test's expectation to make it pass, unless you can say why the old one doesn't apply.

## 4. Types

| TypeScript | C# |
|---|---|
| `interface`, object type | `sealed record`; optional members get `= null` at the end |
| `T[]`, `Map` in state or props | `ImmutableList<T>`, `ImmutableDictionary<K, V>`. The latter has no order; if that matters, use a list |
| `"a" \| "b"` | `enum`. For JSON, name the members with `[JsonStringEnumMemberName("a")]`, and set `UseStringEnumConverter = true` in the `[JsonSourceGenerationOptions]` |
| `{ type: "x"; … } \| { type: "y" }` | a record for each, and `public union Change(Added, Removed);`. A `switch` over it needs no default |
| `null` and `undefined` | both are `null` |
| `() => void`, `(x: T) => void` | `Action`, `Action<T>`, or `Func<Task>` if it's async |
| `ReactNode` | `Node`; for children, `Children` |
| `FormEvent`, `ChangeEvent<…>` | `SubmitEvent`, `ChangeEvent<HtmlInputElement>` |
| `ButtonHTMLAttributes` | `[Rest] Html.ButtonProps? rest` |

**`number` is a decision each time.** `int` for ids and counts, `decimal` for money, `double` for measurements. Look at the data: `int` fails on `1.5` in JSON. `int / int` drops the remainder.

**Make every union of literals an enum**, also for props such as `variant: "primary" | "ghost"`. A plain `string` compiles too, but lets typos through. If the server's types already have the enum, use that one. Write its text only where it leaves C#, such as for CSS classes, addresses and `localStorage`, and in one place:

```csharp
// ButtonVariant.cs
public enum ButtonVariant { Primary, Ghost }

public static class ButtonVariants {
  public static string Slug(this ButtonVariant variant) => variant switch {
    ButtonVariant.Primary => "primary",
    _ => "ghost"
  };
}
```

A `switch` over an enum needs the `_`, even when it names every member. Ids, codes and keys into data stay strings.

**Unions work for loading states too**, and make the page a `switch`:

```csharp
// Loadable.cs
public sealed record Loading;
public sealed record Failed(string Message);
public sealed record Done<T>(T Data);
public union Loadable<T>(Loading, Failed, Done<T>);
```

```csharp
// Loader.csxm
using System.Net.Http.Json;
using System.Text.Json.Serialization.Metadata;

public static class Loader {
  public static Loadable<T> UseJson<T>(HttpClient http, string url, JsonTypeInfo<T> type) {
    var (state, setState) = UseState<Loadable<T>>(new Loading());
    UseEffect(async cancel => {
      setState(new Loading());
      try {
        setState(new Done<T>((await http.GetFromJsonAsync(url, type, cancel))!));
      } catch (HttpRequestException e) {
        setState(new Failed(e.Message));
      }
    }, [http, url, type]);
    return state;
  }
}
```

## 5. What compiles but behaves differently

Nothing warns about these. Check each one that the report or your reading finds.

- **Equality is by value.** Setting an equal record doesn't render again, and an effect with an equal record in its deps doesn't run again. Code that copies an object to force either needs a counter in state. But two lists with the same items aren't equal.
- **An enum in a string gives its C# name.** `` `btn-${variant}` `` was `btn-ghost`, but `$"btn-{variant}"` is `btn-Ghost`, and no style matches. Write `$"btn-{variant.Slug()}"`.
- **A missing key gives an enum's first member**, not `null`: `variants.GetValueOrDefault(id)`, where `variants[id]` was `undefined`. Use `TryGetValue`.
- **What isn't there throws.** `map[key]` gives `undefined` in JavaScript, but a C# dictionary throws, and so does `text[..3]` for a shorter text. One missing key takes the page down. Use `GetValueOrDefault` or `TryGetValue`, and `text[..Math.Min(3, text.Length)]`.
- **`(int)` drops the fraction** that JavaScript kept. Sizes and positions stay `double`.
- **JSON with missing values gives `null`, even where the type says it can't.** Add `RespectNullableAnnotations = true` and `RespectRequiredConstructorParameters = true` to `[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, …)]`, and wrong data throws a `JsonException` instead.
- **`JSON.stringify` leaves out `undefined`; .NET writes `null`.** If the server cares, add `DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull`.
- **`fetch` doesn't throw for a 404, but `GetFromJsonAsync` does.** `SendAsync` and `PostAsJsonAsync` don't: check `IsSuccessStatusCode`.
- **An exception in an async effect goes to the `<ErrorBoundary>`**, where React only logged it. Catch what the page should show.
- **Rounding:** `toFixed(1)` makes `4.3` of `4.25`, but `ToString("F1")` makes `4.2`. Use `decimal`, or `Math.Round(x, 1, MidpointRounding.AwayFromZero)` first. `Math.Round(2.5)` is `2`.
- **Numbers and dates in text use the user's language:** `1234.5.ToString()` can be `1234,5`. For data and URLs, pass `CultureInfo.InvariantCulture`. If the app's texts are in English only, call `Culture.Set(CultureInfo.InvariantCulture)` at the start of `Program.cs`.
- **`toLocaleDateString` with options** has no counterpart: .NET has no format for just the day, month and year in the order of each language. Ask the browser: `Js.String(Js.New("Date", (double)date.ToUnixTimeMilliseconds()).Call("toLocaleDateString", Js.Undefined, Js.Object(("month", "long"), ("year", "numeric"))))`.
- **Regexes are slow** in WebAssembly. For large texts, such as the outlines of a map, a loop over the characters can be several times faster.
- **Sorting:** `localeCompare` is what `OrderBy` does. A plain `sort()` compares codes: `StringComparer.Ordinal`. `List.Sort` can swap equal items; `OrderBy` doesn't.
- **Text:** `StartsWith`, `EndsWith` and `IndexOf` with a string follow language rules. Pass `StringComparison.Ordinal`.
- **Truthiness:** `if (text)` is false for `""` and `0` as well as `null`. Decide which was meant. `{rating && <Stars/>}` shows `0` for a rating of 0, which is usually a bug in the old app.
- **`+input.value`** is `0` for an empty box and `NaN` for text. `int.Parse` throws: use `TryParse`.
- **An `ErrorBoundary` with a "try again" button** gets `reset` in its `fallback`. The class component isn't needed.

What the compiler does catch, but needs a different idea:

- **`UseReducer` has no lazy initializer.** Read the first value with `var (saved, _) = UseState(Load);`, and pass `saved`.
- **`useRef` for the latest callback** becomes `UseEffectEvent`. Rendering must not write to refs.
- **A setter as a callback** works as in React if it comes from `UseState` in the same component, and the prop is an `Action<T>`: `onPick={setName}`. For a setter from a custom hook or a prop, write `onPick={setName.Invoke}`. If the types differ, as with a `Setter<int?>` for an `Action<int>`, write a lambda.
- **`forwardRef`** goes away: `Ref<HtmlButtonElement>? @ref = null` is an ordinary parameter.
- **Early returns with several `if (state.status === …)`** become a `switch` that returns markup.
- **A tag in a variable** (`as: Component = "div"`) becomes a `switch` that returns each element. The [guide](https://github.com/Hosch250/Fibra/blob/main/docs/guide.md) has another way, under "Let the caller choose the element".
- **`<StrictMode>`** goes away.

## 6. Pages

`<Routes>` becomes one `switch`, as the `fibra` skill shows. Then:

| React Router | Fibra |
|---|---|
| layout route with `<Outlet/>` | a component with `children`, around the page: `<ProductsLayout><ProductList/></ProductsLayout>` |
| `useParams()` | a prop: `["products", var id] => <ProductPage id={id}/>` |
| `useSearchParams()` | `address.Query["q"]`, and `navigation.To(address.WithQuery("q", text))` |
| `useNavigate()` | `Routing.UseNavigation().To(…)` |
| `<NavLink>` | `<Link>` with CSS for `[aria-current]`. It's only set on exactly that address. If it should stay on for the pages below, compare `address.Segments` yourself |
| `loader`, `action` | an async effect, and a form action |
| guard, such as `<RequireAuth>` | a component that returns its children or the login page |

In the old app, changing `:id` kept the page's state, and here too. Add `key={id}` only if the old app did.

### Pages that the old app loaded with `React.lazy`

Port them into the app first, as ordinary components. Once everything works, split off what makes the download big. Don't make a project for each page:

1. **Measure.** Publish, and look at the sizes of the `.wasm.br` files in `wwwroot/_framework`, packages included. Then find the group of pages that brings most of the code. Pages that share code belong in one group. In one app, four pages that share a map were half of the code and all of SignalR, and the other five weren't worth a project.
2. **Make two library projects:** one for the lazy pages, and one for what they share with the app. The app refers to both, and the shared one to neither. Give all three the same `RootNamespace` and keep the folders, so that no `using` changes.
3. **In the shared project,** what the others use must be `public`, components too.
4. **The pages** get `[Lazy] public`, and the app puts each in a `<Suspense>` inside an `<ErrorBoundary>` whose fallback offers to try again. The boundary stays in place between pages, and so does its error, so its fallback must also call `reset` when the address changes.
5. **Split the `JsonSerializerContext`** as well. One context for everything keeps every type at startup. `GenerationMode = JsonSourceGenerationMode.Metadata` also makes them smaller.
6. **Styles** move with their pages. The shared project's come first, then the app's, then the lazy ones. Two rules that set the same property on an element must stay in one project. Split a file that styles pages on both sides.
7. **Check the published app:** its first page must not request the lazy project, its packages or its styles.

There's also an experimental setting, `FibraExperimentalSplitting`, that splits a single project when it's published. Its styles and shared JSON context still load at the start. Mention it to the user, but don't choose it for them.

## 7. Styles

- `Button.module.css` moves next to `Button.csxm`. `styles.primary` is `ButtonStyles.Primary`. Without a component of that name, the file's name still makes the constants.
- Other `.css` files next to components are bundled as they are, in the order of their paths. If the order of the imports mattered, check the result.
- **Pictures and fonts go to `wwwroot`.** The styles end up in one file at the app's root, so a `url(…)` is relative to that, not to the `.css` file. Files next to the CSS aren't copied.
- The template's `index.html` has the link to the styles. Move the rest of the old `index.html` there: title, icons, fonts, `lang`.

## 8. JavaScript libraries

A library that doesn't need React can stay. Put its files in `wwwroot` (as one file, made with a bundler if it needs one), and write a small module around it that takes and returns text, numbers and elements:

```js
// wwwroot/charts.js
const drawn = new Map();

export function draw(element, json) {
  const chart = new Chart(element, JSON.parse(json));
  chart.on("click", bar => element.dispatchEvent(new CustomEvent("picked", { detail: bar.name })));
  drawn.set(element, chart);
}

export function remove(element) {
  drawn.get(element)?.destroy();
  drawn.delete(element);
}
```

```js
// wwwroot/main.js, at the top
import * as charts from "./charts.js";
globalThis.charts = charts;
```

```csharp
// SalesChart.csxm
Node SalesChart(string json, Action<string> onPick) {
  var box = UseRef<HtmlDivElement>();
  var pick = UseEffectEvent(onPick);

  UseEffect(() => {
    if (box.Current is not { } element) return null;
    var charts = Js.Runtime.Global("charts");
    charts.Call("draw", element.Handle, json);
    var stop = element.Listen("picked", e => pick((string?)e.Get("detail") ?? ""));
    return () => {
      stop();
      charts.Call("remove", element.Handle);
    };
  }, [json]);

  return <div ref={box}/>;
}
```

- Values are `null`, `string`, `double`, `bool` or `IJsObject`. Functions can't be passed, so the module sends events.
- .NET's `[JSImport("globalThis.charts.draw")]` works too, in a `.cs` file and with `<AllowUnsafeBlocks>`, and it can pass functions. It doesn't work in tests.
- In tests, replace each function before rendering: `screen.Stub("charts.draw", arguments => null)`. That only works for functions of the module, so don't return objects with methods.

## 9. Tests

| React Testing Library | Fibra.Testing |
|---|---|
| `render(<X/>)`, `screen` | `var screen = Render(<X/>);` |
| `getByRole("button", { name: "Save" })` | `screen.GetByRole("button", "Save")` |
| `within(row).getByText("a")` | `row.GetByText("a")` |
| `await user.click(b)`, `user.type(i, "a")` | `b.Click()`, `i.Type("a")`: they aren't async |
| `user.selectOptions`, `user.keyboard("{Escape}")` | `select.Select("Fruit")`, `screen.Press("Escape")` |
| `await waitFor(…)`, `findByText` | `await screen.FindByText(…)` |
| `toHaveTextContent`, `toHaveValue`, `toBeDisabled` | `.Text`, `.Value`, `.IsDisabled` |
| `<MemoryRouter initialEntries={["/cart"]}>` | `var screen = new TestScreen(); Window.Location.Href = "/cart"; screen.Render(<App/>);` |
| `localStorage.setItem` first | the same after `new TestScreen()`: each one has an empty page |
| mocked `fetch`, `msw` | an `HttpMessageHandler`, passed in with the `HttpClient` |
| `useFakeTimers()` | `new TestScreen(time)` with a `FakeTimeProvider` from `Microsoft.Extensions.TimeProvider.Testing`, then `screen.Act(() => time.Advance(…))` |
| snapshot | compare `screen.Html`, or better, what the snapshot was for |

- A fake server that answers at once never shows "Loading…". Start its answer with `await Task.Yield();`, or let the test answer, as `FakeServer.cs` in `samples/Notes/Tests` does.
- After `Unmount()`, a screen can't be used again. Create a new one.
- Hidden elements aren't found, and layout and CSS files aren't simulated.
- Playwright and Cypress tests run against the new app as they are, apart from the address. Use them if they exist, on a Release build: a Debug build is much slower.

## 10. Finish

1. All tests pass, and the build has no warnings.
2. `dotnet publish -c Release`, and try the published app in a browser next to the old one: every page, a reload on a page that isn't the first, a form, an error from the server. Publishing removes unused code, so this can fail where `dotnet run` worked, for example with JSON that needs reflection.
3. The server answers unknown addresses with `index.html`.
4. Tell the user what's done, what differs from the old app and why, which bugs you found in it, and what's left.
