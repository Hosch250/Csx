---
name: fibra
description: Write, change, review or test Fibra components, which are React-style components in C#, written in CSX markup in .csxm files. Use for any work on .csxm files, .module.css files next to them, Fibra.Testing tests, Fibra.Router pages, or hooks and contexts for Fibra. Fibra looks like React and is easily confused with Blazor or Razor, but differs from both.
---

# Writing Fibra components

Fibra is React-style components in C#. The syntax is called CSX: C# with JSX-like markup, in `.csxm` files. Think React with hooks, not Blazor: there's no `@code`, `StateHasChanged`, `EventCallback` or `@onclick`. Everything outside the markup is ordinary C# 15 on .NET 11.

This page has what differs from React. For details, read the matching section of `SPEC.md` in the [Fibra repo](https://github.com/Hosch250/Fibra) (search for its heading; don't read all of it), or copy from `samples/`.

## A component

```csharp
// Counter.csxm
/// <summary>Counts clicks.</summary>
Node Counter(string title, int start = 0, string? hint = null, Action<int>? onChange = null, Children children = default) {
  var (count, setCount) = UseState(start);

  void Add() {
    setCount(count + 1);
    onChange?.Invoke(count + 1);
  }

  return (
    <section>
      <h2>{title}</h2>
      {hint is null ? null : <p>{hint}</p>}
      <button onClick={Add} disabled={count >= 10}>Clicked {count} times</button>
      {children}
    </section>
  );
}

Node CounterPage() => <Counter title="Clicks" start={2}>Up to <b>10</b></Counter>;
```

- A component is a **top-level function that returns `Node`**, with an uppercase name. Its parameters are its props, in camelCase.
- A prop is optional if it's nullable or has a default. `Children children` without `= default` is required.
- Top-level functions that return anything else are errors. Put helpers and custom hooks in a static class, and records in the same file or a `.cs` file.
- Components are `internal` unless marked `public`. The namespace is the project's root namespace plus the folder.
- `Fibra`, `Fibra.Browser` and the hooks are global usings.
- A component can't have the name of a type in the same namespace (CSX0304). If there's a record `Tile`, call the component `TileView`.
- Classes that another source generator fills in, such as a `JsonSerializerContext` or a `[GeneratedRegex]`, go in `.cs` files, because generators don't see each other's output. Contexts (below) work in both.
- Markup only works in `.csxm` files. In `.cs` files, such as `Program.cs`, a tag is a call: `Fibra.Dom.CreateRoot("#app").Render(App.Create(title: "Todos"));`. If the app isn't in the global namespace, `Program.cs` needs a `using` for it.

## A new project

`dotnet new fibra -n Shop` makes an app, and `dotnet new fibra-lib` a library. Fibra isn't on nuget.org yet, so its packages need a folder as their NuGet source: see "Projects and packages" in the [guide](https://github.com/Hosch250/Fibra/blob/main/docs/guide.md).

To serve the app from an ASP.NET Core server, as `samples/Notes` does:

- The server's project refers to the app's project, and calls `app.MapStaticAssets()` and `app.MapFallbackToFile("index.html")`.
- If it sends a content security policy, `script-src` needs `'wasm-unsafe-eval'`.

## Differences from React

| React | Fibra |
|---|---|
| `{ok && <X/>}` | `{ok ? <X/> : null}` |
| `{flag}` renders nothing | a `bool` child is a compile error; so are `DateTime`, `Guid` and enums: use `.ToString(…)` |
| `` `item ${id}` `` | `$"item {id}"` |
| `style={{ color: "red" }}` | `style={new() { color = "red", marginTop = 8 }}` |
| `items.map(i => <li key={i.id}>)` | `items.Select(i => <li key={i.Id}>…</li>)` |
| `useEffect(f)`, `useEffect(f, [])` | `UseEffect(f, Deps.None)`, `UseEffect(f, Deps.Once)` |
| `useRef(null)` | `UseRef<HtmlInputElement>()`, then `input.Current?.Focus()` |
| `<Card {...a} size={1} {...b}/>` | the same, where `a` and `b` are `Card.Props`. Later ones win |
| `{...rest}` | a parameter `[Rest] Html.ButtonProps? rest`, then `<button {...rest}/>` |
| `ref={el => …}` | the same on HTML elements; it can return a cleanup. For lists: `ref={row => { rows[id] = row; return () => rows.Remove(id); }}` |
| `ref` prop | a parameter `Ref<HtmlInputElement>? @ref`; callers write `ref={r}` |
| `useImperativeHandle` | doesn't exist, see Handles |
| `style={{ "--w": "40px" }}` | `style={new() { ["--w"] = "40px" }}`. Numbers get no `px` there |
| `dangerouslySetInnerHTML={{ __html: x }}` | `dangerouslySetInnerHTML={new() { __html = x }}`. It gives warning CSX0202 each time. Only turn that off if no user wrote the HTML |
| `React.memo(X)` | `[Memo]` on the component |
| `React.lazy` | `[Lazy] public Node X()` in a separate project, inside `<Suspense>`. What only that project needs, packages and CSS included, loads with it. A layout goes around the `<Suspense>`, so that it stays while a page loads. Shared code goes in a third project, as `public` components. The setting `FibraExperimentalSplitting` does it without separate projects, but it's experimental: only use it if the user asks (guide, "Load pages on demand") |
| `createContext`, `useContext` | a class, see below |
| React Router | `Fibra.Router`, see Pages |
| `createPortal` | `<Portal target={Document.Body}>` |
| error boundary class | `<ErrorBoundary fallback={(error, reset) => <p>{error.Message}</p>}>` |
| `import styles from` | generated constants, see Styles |

Attributes have React's names (`className`, `htmlFor`, `onClick`), and wrong ones are compile errors.

**What can be a child:** elements, text, `char`, numbers, `Children`, lists of elements or nodes, and `null` for nothing. A list of strings can't. `children.Any()` says whether there are any: `{children.Any() ? children : "Feedback"}`.

## State

- **Never change state in place.** Equality is C# equality, so use records and `ImmutableList<T>` or `ImmutableArray<T>`, not `List<T>` or arrays (CSX1301).
- `UseState` and `UseReducer` take an optional `IEqualityComparer<T>` as the last argument, for example to skip renders when a new list has the same content. It doesn't make `List<T>` safe: a comparer of the content never sees a change in place. If state must be changed in place, pass `StateComparer.AlwaysChanged<List<int>>()`, which also turns off CSX1301. Deps and `[Memo]` still don't see such a change.
- **The updater form** `setCount(c => c + 1)` works only on a name from `var (count, setCount) = UseState(…)` in a `.csxm` file. Everywhere else (`.cs` files, a setter that came in as a prop) write `setCount.Update(c => c + 1)`.
- Use the updater after an `await`, in timers, and when setting twice in a row (CSX1303). It can't be `async`.
- Give the type when the first value doesn't: `UseState<string?>(null)`, `UseState<ImmutableList<Order>>([])`.
- `UseReducer<TState, TAction>(reduce, initial)`: records make good actions.
- **A setter as a prop** of type `Action<T>` is `onPick={setTab}`, if it comes from `UseState` in the same component. Everywhere else, such as in a longer expression or in a `.cs` file, write `setTab.Invoke`. If the types differ, write a lambda: `onPick={tab => setTab(tab)}` for a `Setter<int?>` and an `Action<int>`.

## Slow updates

- `var (isPending, startTransition) = UseTransition();` and `startTransition(() => setFilter(x))`: the old page stays usable while the new one renders. A transition to `[Lazy]` content keeps the old content instead of the `<Suspense>` fallback.
- An async one is `startTransition.Async(async () => { … })`. Passing an `async` function to `startTransition` itself is error CSX1304. State set after an `await` still belongs to the transition.
- `var shown = UseDeferredValue(text);` lags behind `text`. Pass it to the slow part, and mark that component `[Memo]`, or it renders with every key anyway.
- Never put the text of an `<input>` in a transition: the box would lag.
- Components can render more than once before anything shows, so rendering must not change anything outside, refs included.

## Effects and async

```csharp
// Order.cs
using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace MyApp;

public sealed record Order(int Id, string Name);

[JsonSerializable(typeof(ImmutableList<Order>))]
internal sealed partial class OrderJson : JsonSerializerContext;
```

```csharp
// OrderList.csxm
using System.Collections.Immutable;
using System.Net.Http.Json;

Node OrderList(HttpClient http, int customerId) {
  var (orders, setOrders) = UseState<ImmutableList<Order>?>(null);
  var (error, setError) = UseState<string?>(null);

  UseEffect(async cancel => {
    setOrders(null);
    setError(null);
    try {
      setOrders(await http.GetFromJsonAsync($"api/orders/{customerId}", OrderJson.Default.ImmutableListOrder, cancel) ?? []);
    } catch (HttpRequestException) {
      setError("The orders couldn't be loaded.");
    }
  }, [http, customerId]);

  if (error is not null) return <p role="alert">{error}</p>;
  if (orders is null) return <p>Loading…</p>;
  return <ul>{orders.Select(order => <li key={order.Id}>{order.Name}</li>)}</ul>;
}
```

- **Load data in an async effect** and pass its token on: it's cancelled when the deps change or the component goes away. There's no Suspense for data; `<Suspense>` is only for `[Lazy]` code.
- For JSON, use a source-generated `JsonSerializerContext` as above, because publishing trims away what reflection needs. It must be in a `.cs` file.
- An effect with a cleanup returns an `Action`, or `null` for none. `Window.SetInterval`, `Window.SetTimeout` and `Window.Listen` return the action that stops them: `UseEffect(() => Window.SetInterval(Tick, 1000), Deps.Once)`. Type the parameter to get a typed event: `Window.Listen("keydown", (KeyboardEvent e) => …)`. Options go last: `new() { Capture = true }`.
- `Window.Listen` and `element.Listen` need `new() { Passive = false }` if the handler calls `PreventDefault` on a touch or wheel event. Browsers ignore the call otherwise.
- A `ResizeObserver` stops with `Dispose`: `var observer = new ResizeObserver(_ => …); observer.Observe(element); return observer.Dispose;`.
- `UseRef<HtmlDivElement>().Current` can be `null`, and so can `UseRef("a").Current`: C# can't tell that it has a first value.
- Elements have `ScrollIntoView(block: "nearest")`, `ScrollTo(x, y)` and `Dataset["zoom"]`, for `data-zoom`.
- For a value outside of the components: `UseSyncExternalStore(onChange => Window.Listen("resize", _ => onChange()), () => Window.InnerWidth)`. The first function subscribes and returns the action that unsubscribes. The second must return an equal value as long as nothing changed.
- For browser APIs without a binding: `Js.New("Intl.NumberFormat", "de", Js.Object(("style", "percent"))).Call("format", 0.5)`, or `Handle.Call(…)` on any browser object.
- List every captured prop and local in the deps (CSX1003). Setters and refs can be left out.
- If an effect must read the latest value of something without starting again when it changes, put that part in an effect event and leave it out of the deps: `var onTick = UseEffectEvent(() => setTotal(t => t + step));`, then `UseEffect(() => Window.SetInterval(onTick, 1000), []);`. Lambdas with parameters need their types, and there can be two at most: `UseEffectEvent((string text) => …)`.
- Hooks go at the top level of a component or another hook, before any early `return` (CSX1001, CSX1002).

## Events and forms

- Handlers are `() => …`, `e => …`, a method, or an `async` version of these. `e` is typed: `e.Target.Value`, `e.Target.Checked`, `e.Key`, `e.PreventDefault()`.
- Declare handlers on your own components as `Action`, `Action<T>` or `Func<Task>`.
- `<form action={Save}>` takes a function, with `FormData` as an optional parameter: `async Task Save(FormData data)`, `data.Get("name")`, `data.GetFile("photo")`.
- For what the server answered, use `UseActionState`. Write the types out: `var (error, send, isPending) = UseActionState<string?, FormData>(async (last, data) => await Save(data), null);`, then `<form action={send}>`.
- A component inside a form, such as a shared button, knows whether it's being sent: `UseFormStatus().IsPending`. It doesn't see a form that it returns itself.
- To show a change before the server confirms it: `var (shown, show) = UseOptimistic<ImmutableList<Note>, Note>(notes, (all, note) => all.Add(note));`. Call `show(note)` only in an async form action, in `UseActionState`'s action or in `startTransition.Async(…)`, and set the real state at the end of it. After a failure there's nothing to undo. `samples/Notes` does this.

## Custom hooks

```csharp
// Toggles.csxm
public static class Toggles {
  public static (bool isOn, Action toggle) UseToggle(bool initial = false) {
    var (isOn, setIsOn) = UseState(initial);
    return (isOn, UseCallback(() => setIsOn.Update(on => !on), Deps.Once));
  }
}

Node Details(string summary, Children children) {
  var (isOpen, toggle) = Toggles.UseToggle();
  return (
    <div>
      <button aria-expanded={isOpen} onClick={toggle}>{summary}</button>
      {isOpen ? children : null}
    </div>
  );
}
```

The name must start with `Use`, in `.cs` files too, or its hooks are errors (CSX1002). A hook can return handlers and attributes for an element, which the caller spreads: `<div {...Presses.UsePress(Open)}>`. For SVG elements, they're `Html.SvgProps`.

```csharp
// Presses.cs
public static class Presses {
  public static Html.HtmlProps UsePress(Action onPress) => new() {
    onPointerDown = Html.onPointerDown.Of(e => { if (e.Button == 0) onPress(); }),
    ["aria-label"] = "Open",
  };
}
```

## Handles

To let a parent call something in a child, as with `useImperativeHandle`, the parent passes a ref, and the child fills it in a layout effect:

```csharp
// Map.csxm
public sealed record MapHandle(Action Reset);

Node Map(Ref<MapHandle>? handle = null) {
  var (zoom, setZoom) = UseState(1);

  UseLayoutEffect(() => {
    if (handle is null) return null;
    handle.Current = new(() => setZoom(1));
    return () => handle.Current = null;
  }, [handle]);

  return <button onClick={() => setZoom(zoom + 1)}>Zoom {zoom}</button>;
}

Node MapPage() {
  var map = UseRef<MapHandle>();
  return <><Map handle={map}/><button onClick={() => map.Current?.Reset()}>Reset</button></>;
}
```

## Contexts

```csharp
// Theme.csxm
public sealed record Theme(string Name);

public sealed partial class ThemeContext : Context<Theme> {
  public static Theme Default => new("light");
}

Node Toolbar() {
  var theme = ThemeContext.Use();
  return <p>The theme is {theme.Name}</p>;
}

Node ThemedPage() => <ThemeContext value={new Theme("dark")}><Toolbar/></ThemeContext>;
```

For shared state that changes, put the state in a provider component and give the context a record with the data and the functions that change it, wrapped in `UseMemo`. `samples/Notes` is a complete example, with a server.

## Pages

With the package `Fibra.Router`, put `<Router>` around the app and choose the page with a `switch`. There's no route table, `<Route>`, `<Outlet>` or `useParams`.

```csharp
Node App() => <Router><nav><Link to="/orders">Orders</Link></nav><CurrentPage/></Router>;

Node CurrentPage() => Routing.UseAddress().Segments switch {
  [] => <HomePage/>,
  ["orders"] => <OrdersPage/>,
  ["orders", var id] => <OrderPage id={id}/>,
  _ => <NotFoundPage/>
};
```

- A layout that pages share is a component with `Children children`: `["orders", var id] => <OrdersLayout><OrderPage key={id} id={id}/></OrdersLayout>`. It keeps its state while the pages in it change. The `key` gives each order its own state.
- `Routing.UseAddress()` has `Path`, `Segments`, `Query["page"]`, `Hash` and `WithQuery("page", "2")`. Its `Hash` has no `#`, but `Window.Location.Hash` does. Escape text that you put into a path: `$"/tags/{Uri.EscapeDataString(tag)}"`.
- `var navigation = Routing.UseNavigation();`, then `navigation.To("/orders", replace: true)` in a handler or an effect, not while rendering. For a page's own back button: `if (navigation.CanGoBack) navigation.Back(); else navigation.To("/orders");`.
- `index.html` needs `<base href="/">`, and the server must answer unknown addresses with `index.html`.
- In a test: `var screen = new TestScreen(); Window.Location.Href = "/orders/5"; screen.Render(<App/>);`

## Lists

Each element in a list needs a `key` from its item, not its index. The analyzer (CSX1201) finds most missing ones. It doesn't look into a method that builds the element, as in `orders.Select(ToRow)`, so check those yourself.

## Styles

`Card.module.css` next to `Card.csxm` gives the constants `CardStyles.Card` and `CardStyles.IsOpen` for `.Card` and `.is-open`. There's no import. Join classes with a string: `className={isOpen ? $"{CardStyles.Card} {CardStyles.IsOpen}" : CardStyles.Card}`. `index.html` needs one `<link rel="stylesheet" href="{project name}.styles.css">`.

Other `.css` files are bundled too, unchanged, in the order of their paths. If one must come after another, put numbers in the names: `01-base.css`. Styles of a `[Lazy]` project come after the app's, once it loads, and then stay. So two rules that set the same property on an element belong in one project.

## Markup details

- After a cast, wrap markup in parentheses: `(Node)(<p/>)` (CSX0009).
- A comment between tags is `{/* … */}`.
- Lines of text are trimmed and joined as in JSX. Write `{" "}` for a space at a line's end.
- Names that are C# keywords need no `@` in markup: `<input checked/>`, `<label htmlFor="a">`.

## Check your work

1. `dotnet build` reports errors at their place in the `.csxm` file. Fix warnings too: they're mostly real bugs, such as missing deps.
2. Write tests with `Fibra.Testing`, in a `.csxm` file of an xUnit project. They run the real renderer without a browser:

```csharp
// CounterTests.csxm
public class CounterTests {
  [Fact]
  public void CountsClicks() {
    var changes = new List<int>();
    var screen = Render(<Counter title="Clicks" onChange={changes.Add}/>);
    screen.GetByRole("button").Click();
    Assert.Equal("Clicked 1 times", screen.GetByRole("button").Text);
    Assert.Equal([1], changes);
    Assert.Empty(screen.Warnings);
  }
}
```

- Prefer `GetByRole("button", "Save")`, `GetByLabelText` and `GetByText`. `QueryBy…` returns null when there's nothing, and `await screen.FindBy…` waits for something that comes later.
- Actions: `Click`, `Type("Milk\n")`, `Clear`, `Press("Escape")`, `Select`, `Upload`.
- `screen.Warnings` has the renderer's warnings, such as missing or duplicate keys. Printing `screen` shows the HTML.
- Replace a server with an `HttpMessageHandler`, as `samples/Notes/Tests/FakeServer.cs` does.
- Layout and CSS files aren't simulated. For those, `dotnet run` the app and look at it in a browser. Tests that run in a browser should use a Release build (`-c Release`), because a Debug build is much slower.
