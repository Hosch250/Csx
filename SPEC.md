# Fibra: React-style components in C#

Status: draft spec, v0.4 (2026-12-24)

## 1. Goals and non-goals

**Goals**

1. Write UI components as C# functions with embedded markup, using the React model: function components, props, hooks, immutable element trees, keyed reconciliation, one-way data flow.
2. Render with a C# reconciler that runs in .NET WebAssembly and drives the browser DOM (section 7).
3. Component libraries ship as ordinary NuGet packages. You use one by adding a `PackageReference` and a `using`. Nothing gets registered.
4. Editor support as good as plain C#: completion, hover, go to definition, find references, rename, and errors and warnings at the right spot in the `.csxm` file, in both the editor and `dotnet build`.

**Non-goals**

- Blazor or Razor patterns: no `@code`, no component classes holding state in fields, no `RenderTreeBuilder`, no `[Parameter]` properties, no `StateHasChanged`.
- Server-side rendering, React Native and DevTools in v1. Section 12 lists them as later phases.
- Compiling to JavaScript, or rendering with React. The result would be a worse TSX: only part of C# and few NuGet packages would work, and TypeScript already does that job. What Fibra adds is all of C# and .NET in the browser.

## 2. File format

### 2.1 File extension

Files use **`.csxm`**. Plain `.csx` is already taken: it is the C# script format, and the C# extension, `dotnet-script` and VS Interactive all claim it. **CSX** is the name of the syntax, C# with markup, so the diagnostic codes start with it too. **Fibra** is the project: its packages, namespaces and tools.

### 2.2 What a `.csxm` file can contain

- `using` directives, including `using static` and `global using`.
- An optional file-scoped namespace. Without one, the namespace is `RootNamespace` plus the folder path, as Razor does it.
- Any number of **component declarations** (2.3).
- Ordinary C# type declarations: records for state, enums, static helper classes, and classes of custom hooks (4.4). Types and components can come in any order.

A component declaration is a top-level function that returns `Node`. Top-level functions aren't allowed in C# outside the entry file, so the lowering moves each one into a generated type (6.3). No new keyword is needed.

A top-level function that returns anything other than `Node` is error **CSX0302**. Helpers and hooks go in classes.

### 2.3 Component declarations

```csharp
[accessibility] Node Name[<TypeParams>](parameters) [where ...] { body }
```

- Accessibility defaults to `internal`, as for C# types. A library's components are part of its API only when marked `public`, much like an explicit `export` in JavaScript. `file` is also allowed.
- **Parameters are props.** A parameter without a default value is a required prop; one with a default is optional.
- **Default values must be C# compile-time constants**, as for any C# optional parameter. The lowering applies them **inside the component**, not at the call:
  - the generated `Props` records which props the caller left out, and `Render` fills those in from the component's own defaults;
  - changing a default in a NuGet library therefore takes effect without consumers recompiling (C# normally copies defaults into each caller).
- **A nullable parameter is optional and defaults to `null`**, with no `= null` written. This covers `string?`, `Action?`, `int?` and unconstrained `T?`, where it means `default`. It's the counterpart of TypeScript's `subtitle?: string` and React's missing-prop `undefined`. To make a nullable prop required (the caller must pass it, even if only `null`), mark it `[RequiredProp]`. The name avoids clashing with `System.ComponentModel.DataAnnotations.RequiredAttribute`. `Fibra.Sdk` turns on nullable reference types in `.csxm` files, so `string?` always means what it says.
- Required and optional props can come in any order. Markup always passes props by name, so the lowering moves optional parameters to the end of the generated `Props` constructor, as C# requires.
- A parameter named `children` of type `Children` takes the nested content.
- **A lambda as children (render props).** If the `children` parameter has a delegate type, the content between the tags must be exactly one expression of that type, usually a lambda:

  ```csharp
  Node List<T>(IReadOnlyList<T> items, Func<T, Node> children) =>
    <ul>{items.Select(children)}</ul>;

  <List items={orders}>
    {o => <li key={o.Id}>{o.Name} – {o.Total}</li>}
  </List>
  ```

  - It lowers to the same named argument as any other prop: `List.Create(items: orders, children: o => …)`. So `T` is inferred from `items`, and the lambda's parameter is typed, with completion inside it.
  - Anything else between the tags is error **CSX0311**, which names the expected delegate type. That includes text, more than one child, and markup that isn't a lambda.
  - The lowering recognizes only a lambda here. Pass a method or a variable as a named prop: `children={renderOrder}`. The language server offers that as a code fix. In the same project, the lowering knows only `Func` and `Action` as delegate types; with another one, wrong content is Roslyn's error that a collection can't convert to it.
  - It's only syntax: passing the same function as a named prop works too. React developers will expect `<List>{item => …}</List>` to work, and since hooks arrived React code uses render props much less, so custom hooks are often the simpler choice.
- **Remaining props: `[Rest]`.** One parameter can be marked `[Rest]`. It collects every attribute the caller passes that isn't a declared parameter, the counterpart of React's `{ variant, ...rest }`:

  ```csharp
  Node Button(string variant, [Rest] Html.ButtonProps? rest) =>
    <button className={variant} {...rest}/>;

  <Button variant="primary" onMouseEnter={Highlight} aria-label="Save"/>
  ```

  - Its type must be a props type: an intrinsic element's (`Html.ButtonProps`, `Html.HtmlProps` for the attributes every element shares) or another component's `Props`, for components that wrap other components. Anything else is error **CSX0306**, and more than one `[Rest]` parameter is error **CSX0305**.
  - **It stays typed.** The collected attributes lower to an object initializer, `rest: new Html.ButtonProps { onMouseEnter = Highlight, … }`. Completion therefore offers the declared props and every property of the rest type, and an attribute neither has is still a compile error. Unlike JavaScript's `...rest`, a typo doesn't slip through to the DOM.
  - `data-*` and `aria-*` attributes go into the rest when its type is an intrinsic element's.
  - A declared parameter takes priority over a rest property of the same name. In the example, `className` belongs to `Button` if `Button` declares it, and `Button` decides whether to pass it on.
  - Without a `[Rest]` parameter, an unknown attribute is an error, as before.
- `key` is reserved, as in React, and can't be a parameter name.
- **A component can receive a ref** to pass on to an element inside it, as in React 19. Declare a `Ref<T>?` parameter named `@ref` (`ref` is a C# keyword, so it needs the `@`), then pass it on with `ref={@ref}`. Callers still write `ref={r}`. A parameter named `@ref` of any other type is error **CSX0303**.
- The body is ordinary C# with markup expressions in it (section 3).
- The name must start with an uppercase letter, because a lowercase tag means an HTML element (3.2). A lowercase name is error **CSX0301**.
- `[Memo]` on a component skips re-rendering when the new props equal the old ones (record equality), like `React.memo`.
- **Name clashes.** A component is a type, so it shares its namespace with every other type. A component `Order` and a record `Order` in the same namespace collide. Convention: keep components in their own namespace, for example a `Components` folder. When this happens, the CSX diagnostic **CSX0304** names both declarations, instead of Roslyn's general CS0101.

```csharp
using static Fibra.State;

Node Greeting(string name, int age = 18, Children children = default) {
  return (
    <section>
      <h2>Hello, {name} ({age})</h2>
      {children}
    </section>
  );
}
```

Apart from markup and top-level component functions, `.csxm` files are plain C#. Hook results are deconstructed with `var`:

```csharp
var (count, setCount) = UseState(0);
```

### 2.4 Components as values

React components are plain functions, so React code passes them around. CSX components are types, and C# can't keep a type in a variable and still check its props. So each component also gets a **value**: a generated static property `Component` of type `Component<TProps>`.

```csharp
Node Layout(Component<Header.Props> header, Children children) {
  var Header = header;   // a tag must start uppercase, as in React
  return (
    <div>
      <Header title="Orders"/>
      {children}
    </div>
  );
}

<Layout header={Header.Component}>…</Layout>
```

- **One lowering for types and values.** The lowering runs before Roslyn, so it can't know whether `Header` in `<Header/>` is a component type or a variable. It doesn't need to. Every uppercase tag lowers to `X.Create(named props…)`, and Roslyn binds it:
  - if `X` is a component type, to its static `Create` (6.3);
  - if `X` is a value of type `Component<TProps>`, to a generated extension method `Create` on `Component<TProps>`, with the same named parameters as the static one.

  Either way the props are checked, and completion offers them. The extension methods live in the component's own namespace. Code that can name `Header.Props` for the variable's type has that namespace in scope already, in all but a few cases such as a fully qualified name.
- **Calling `Create` directly** works in C# code too: `{header.Create(title: "Orders")}` renders a component value without the `var Header` step.
- **Choosing a component at runtime:** `var Tag = isLink ? Link.Component : Button.Component;` then `<Tag href={url}>Go</Tag>`, if both take the same props type.
- **Case decides, as in React.** A lowercase tag is always an HTML element, so `<header/>` is HTML's `<header>` even if a variable named `header` is in scope. Copy the value into a PascalCase local, as above, or call `Create` directly. A dotted tag such as `<Ui.Button>` is always a component (3.2).
- **Equality.** Two `Component<TProps>` values are equal when they name the same component, so they work as deps and as `[Memo]` props.
- **Not `typeof`.** A `System.Type` prop would lose props checking and need reflection, which trimming in WebAssembly breaks. Use `X.Component`.

## 3. Markup syntax

### 3.1 Where markup can start

C# never has `<` at the start of an expression, so markup can be told apart from C# without guessing. An element starts at `<` when both of these hold:

1. The previous significant token puts us at the start of an expression: `(` `[` `,` `=` `=>` `return` `?` `:` `??`, `select` in a query, a `{` that opens an attribute value hole, a markup child hole, or an initializer (`new List<Node> { <li/> }`, `new() { header = <h1/> }`, an array initializer after `=`); **and**
2. The next character is a letter, `_` or `>` (a fragment).

The scanner tells an initializer `{` from a block `{` by what comes before it: `new T`, `new T(…)`, `new()`, `new[]` or `=` start an initializer. A statement can't start with `<`, so a block `{` never needs to allow markup.

Exceptions the scanner tracks:

| Context | Meaning of `<` |
|---|---|
| after `is`, `case`, `and`, `or`, `not` | relational pattern (`x is < 5`) |
| at the start of a switch-expression arm (`switch {` or a `,` inside it) | relational pattern |
| after an identifier, `)` or `]` | comparison or type arguments |

Markup can't be a pattern, so these exceptions don't cost any expressiveness.

**Casts.** After `)`, `<` is always a comparison. C# makes the same call for `(x) < y`, and the scanner can't tell a cast from a parenthesized value without semantic analysis. To cast markup, wrap it in parentheses: `(Node)(<div/>)`. Without them, C# would report many confusing syntax errors, so the parser recognizes the cast and reports only CSX0009, and the language server offers a code fix that adds the parentheses. Only parentheses where markup could start can be a cast:

- `(Node?)`, `(string)`, `(Node[])` and `(List<Node>)` can't be values, so a tag after them is always this error.
- `(Node)` could be a value, as in `(count) <limit`. It's the error only when a complete element without syntax errors follows. Otherwise it stays a comparison.

**Possible later: casts without parentheses.** The parser already finds these casts and reads the element after them, so it could accept `(Node)<div/>` instead of reporting it. We chose the error for now, because it keeps one simple rule: after `)`, `<` is a comparison. What accepting them would cost:

- After a plain name such as `(Node)`, the element counts only once it's complete. So `(Node)<di` has no completion, and an unfinished tag gets C#'s errors for a comparison.
- The editor's TextMate grammar can't look ahead for the end of the element, so it would color some of these casts or comparisons wrong.
- `(a) <b> c` can be valid C# with user-defined operators. If a `</b>` follows somewhere, even in a string, it would be read as markup. The error has this problem too, but only in theory.

### 3.2 Elements

| Form | Meaning |
|---|---|
| `<div …>` (starts lowercase) | intrinsic HTML or SVG element, checked against the element catalog (5.4) |
| `<Greeting …>` (starts uppercase) | component, found by **normal C# name lookup**: usings, namespaces, aliases |
| `<Ui.Button …>` | qualified component name |
| `<List<Order> items={…}/>` | explicit type arguments. Usually not needed: they're inferred from the props, because each tag lowers to a generic method call (6.3) |
| `<>…</>` | fragment |
| `<Fragment key={id}>…</Fragment>` | fragment with a key |

### 3.3 Attributes

| Form | Meaning |
|---|---|
| `name="text"` | string literal, with JSX entity rules |
| `name={expr}` | any C# expression |
| `name` (no value) | `true`, as in React: `<Panel collapsible/>` sets a `bool` or `bool?` prop. On a prop of any other type it's a type error at the attribute |
| `{...props}` | spread. On a component: a value of its `Props` type, or a `with` expression on one. On an intrinsic element: a value of that element's props type or a base of it, such as a `[Rest]` parameter (2.3). As in JSX, source order decides: attributes after the spread override it, attributes before it are overridden. Only the properties the value actually sets are applied. See below for components |
| `data-x`, `aria-x` | allowed on intrinsic elements, where they go into a string dictionary, and on components whose `[Rest]` parameter has an intrinsic props type (2.3) |
| `key={expr}` | reconciliation key. Not passed to the component |
| `ref={r}` | a `Ref<T>` from `UseRef`, or on an intrinsic element also a function (below). On a component, it goes to the component's `@ref` parameter (2.3); a component without one is a compile error |

Names are exactly the C# parameter names, which are camelCase by convention, so `<Greeting name="Ann"/>` matches `string name`. Intrinsic attributes use React's DOM names: `className`, `htmlFor`, `onClick`, `tabIndex`.

**Spreads on components** can stand anywhere, and there can be several: `<Card size={1} {...a} hint="x" {...b}/>`. The last one that sets a prop wins. A `Props` value has no record of what was left out, so this is what counts as set:

- a required prop, always. An attribute before the spread can't change it;
- a prop with a default value, once something was passed for it, even the default itself;
- any other optional prop, when it isn't null, or for a type without `?`, such as `Children children = default`, when it isn't that type's default value.

`[Rest]` parameters with an intrinsic props type are merged attribute by attribute. One with a component's props counts as a whole. Attributes that would go to a `[Rest]` parameter can't be written next to a spread; put them in the value.

**Functions as a ref** get the element when it mounts, typed as the element: `ref={input => input?.Focus()}`. There are two shapes, as in React 19:

- One that returns nothing is called with null when the element goes away.
- One that returns an `Action` isn't. The action runs instead: `ref={row => { rows[id] = row; return () => rows.Remove(id); }}`.

A lambda is a new function in each render, so the old one is told that the element is gone, and the new one gets it again. To avoid that, wrap it in `UseCallback`. So one that sets state on each call never ends. Exceptions go to the nearest `ErrorBoundary`. A component's `@ref` parameter only takes a `Ref<T>`.

**Names that are C# keywords.** You never write `@` in markup. Element and attribute names such as `<object>`, `<base>`, `<var>` and `checked` are written as plain names, and the generated C# escapes them (`@checked`, `Html.@object`). The source map points the escaped name back at what you wrote, so completion, hover and errors show `checked`. This also covers component props declared as `@ref` (2.3) or `@default`: callers write `ref={r}` and `default={x}`.

Style uses target-typed `new` instead of a JavaScript object literal:

```csharp
<div style={new() { color = "red", marginTop = 8 }} />
```

### 3.4 Children and text

- The whitespace and text rules are JSX's: lines are trimmed, blank lines dropped, and `{" "}` gives an explicit space.
- `{expr}` children lower to a call, `Html.Child(expr)`, whose parameter is a `Node?`, so they must convert to `Node`. `Node` is a C# 15 union (5.1) of:
  - `string` and `char`;
  - the built-in number types, formatted with the current culture, as `ToString()` does in C#; a project can switch to the invariant culture;
  - `Element`, `IEnumerable<Node>`, `IEnumerable<Element>` (what `Select` returns for a lambda with markup) and `Children`.

  `null` is allowed too, and renders nothing, also as a number or a list that may be null: `{text?.Length}`, `{isOpen ? rows.Select(…) : null}`. `Child` copies lists, so a lazy query runs while the component renders.

  Other values, such as a `DateTime` or a `Guid`, need an explicit `.ToString(…)`, which also makes their format visible.
- **`bool` doesn't convert to `Node`.** React renders `true` and `false` as nothing so that `{cond && <X/>}` works. CSX has no `&&` form, so a `bool` child can only be a mistake, and it's a compile error: `<p>Admin: {user.IsAdmin}</p>` fails, where React would quietly show "Admin: ". Write `{user.IsAdmin.ToString()}` to show the value.
- **Anything else is a compile error**, not React's runtime "Objects are not valid as a React child".
- Because the child is an argument of type `Node?`, a ternary can mix kinds: `{isLoading ? "Loading…" : <Table rows={rows}/>}`. C# gives the conditional the target type `Node?`.
- Conditionals use the ternary: `{isOpen ? <Panel/> : null}`. C# has no truthy `&&`, so `{isOpen && <Panel/>}` doesn't compile, and CSX doesn't add one.
- Lists: `{orders.Select(o => <Row key={o.Id} order={o}/>)}`. Analyzer **CSX1201** warns when an element in a list has no `key`: in a lambda such as this one, a query expression, a collection expression, a list that a loop fills with `Add`, `Insert` or `rows[i] = …`, or a `yield return`. It doesn't look into a method that only returns the element, as in `orders.Select(ToRow)`, so the renderer also warns, in the browser's console, once for each kind of element in each component. Neither warns about the content of a tag, whose order is fixed. The code fix of CSX1201 adds a key if the item has an `Id` or `Key`, or is a string, number or enum itself.
- The renderer's warnings about mistakes in the code are for development: elements without a key, two children with the same key, and a `[Lazy]` component without a `Suspense` (5.11). They only appear when .NET's application environment is `Development`: the default for builds, but not for `dotnet publish`. `<WasmApplicationEnvironmentName>` in the project sets the environment, and so does `withApplicationEnvironment` in main.js. Release builds for other environments leave the code out, unless the project sets `<FibraDevelopmentWarnings>true</FibraDevelopmentWarnings>`. Component tests always get them.

## 4. Hooks

### 4.1 API (`Fibra.State`, a global using that `Fibra.Sdk` adds)

| Hook | Signature, roughly | Notes |
|---|---|---|
| `UseState` | `(T value, Setter<T> set) UseState<T>(T initial)`, also takes `Func<T>`, and a comparer (4.2) | the setter takes a value or an updater (below): `set(5)` or `set(prev => prev + 1)` |
| `UseReducer` | `(TState, Action<TAction>) UseReducer(Func<TState,TAction,TState>, TState)` | also takes a comparer (4.2) |
| `UseEffect` | `UseEffect(Func<Action?> effect, Deps deps)` | returns a cleanup, or `null` for none. Deps are a collection expression: `[id, filter]` |
| `UseEffect` (no cleanup) | `UseEffect(Action effect, Deps deps)` | for effects with nothing to clean up. A lambda that returns an `Action` still binds to the cleanup overload, because C# prefers a delegate with a matching return type over a `void` one |
| `UseEffect` (async) | `UseEffect(Func<CancellationToken, Task> effect, Deps deps)` | the token is cancelled on cleanup. This is better than React, where you track stale responses by hand |
| `UseEffect` (async, no token) | `UseEffect(Func<Task> effect, Deps deps)` | so that `async () => …` doesn't bind to the `Action` overload as `async void`; C# prefers the overload that returns `Task`. Exceptions are reported, not lost. Analyzer **CSX1004** (info) suggests the token overload |
| `UseLayoutEffect` | the same overloads as `UseEffect` | runs before paint |
| `UseMemo` | `T UseMemo<T>(Func<T>, Deps)` | |
| `UseCallback` | `TDelegate UseCallback<TDelegate>(TDelegate, Deps)` | |
| `UseRef` | `Ref<T> UseRef<T>(T initial = default)` | `.Current` |
| `XContext.Use()` | `T Use()`, on each context class | reads the nearest provided value (4.5) |
| `UseTransition` | `(bool isPending, TransitionStarter startTransition) UseTransition()` | updates that may take their time (4.6) |
| `UseDeferredValue` | `T UseDeferredValue<T>(T value)`, also takes a value for the first render | (4.6) |
| `UseActionState` | `(TState state, Func<TInput, Task> run, bool isPending) UseActionState(Func<TState, TInput, Task<TState>>, TState)` | the result of the last action (4.7) |
| `UseOptimistic` | `(T shown, Action<TUpdate> show) UseOptimistic(T value, Func<T, TUpdate, T>)`, or without the function | a change that the server hasn't confirmed (4.7) |
| `UseFormStatus` | `FormStatus UseFormStatus()` | whether the form around the component is being submitted (4.7). In `Fibra.FormHooks`, also a global using |
| `UseEffectEvent` | `Action UseEffectEvent(Action)`, also for functions with up to two parameters, with or without a result | the latest state in an effect (below) |
| `UseId`, `UseSyncExternalStore` | as in React | |

**Left out on purpose:** `UseImperativeHandle` (take a `Ref` as a prop, 2.3, and fill it in a layout effect), `UseInsertionEffect` (it's for libraries that create CSS while the app runs; see 5.12) and `UseDebugValue` (there are no DevTools).

`Deps` has `[CollectionBuilder]` so that `[a, b]` works (C# 12). The `None` and `Once` statics stand for React's "no array" and `[]`.

**`UseEffectEvent`** is for the part of an effect that reads something without depending on it:

```csharp
var onTick = UseEffectEvent(() => setTotal(t => t + step));
UseEffect(() => Window.SetInterval(onTick, 1000), []);   // a new step doesn't start the timer again
```

The returned function calls the callback of the latest render that reached the page. It stays the same object, so CSX1003 doesn't ask for it in the deps. In React it's a new one each time, and may only be used in effects; here, event handlers can call it too. Calling it while a component renders throws.

**Setters take a value or an updater, as in React:**

```csharp
var (count, setCount) = UseState(0);

setCount(count + 1);     // a plain value
setCount(c => c + 1);    // an updater, from the latest state
```

**How.** C# can't do this natively. A variable has one type, a delegate has no overloads, and a lambda can't convert to a struct. So:

- `Setter<T>` is a named delegate that takes a value, so `setCount(5)` is ordinary C# and works everywhere.
- Updaters go through an extension method on `Setter<T>`: `setCount.Update(c => c + 1)`. It also works everywhere.
- **The lowering rewrites the short form.** In a `.csxm` file, the lowering tracks names declared by `var (x, setX) = UseState(…)`, within their scope, including shadowing, lambdas and local functions. A call on such a name whose argument is a lambda becomes `setX.Update(…)`. The lowering is syntactic, so it can tell a lambda from a value, but not a setter from other names except by tracking where it was declared.
- **Where the tracking can't reach, write `.Update` yourself.** That means custom hooks in `.cs` files, a setter received as a prop (`Setter<string> onChange`), setters returned from custom hooks or stored in fields, and `state.Item2`. There, `setX(c => …)` is Roslyn's "cannot convert lambda expression to int". The language server rewords it as "use `setX.Update(…)` for an updater" and offers a fix. So nothing changes meaning without warning: the code either does what it looks like or doesn't compile.
- **A setter goes to a prop of type `Action<T>`** by its name: `<Picker onPick={setX}/>`. C# doesn't convert one delegate type to another, so for a tracked setter the lowering writes `setX.Invoke`. It only does so when the prop's type is written as `Action<…>`: a `Setter<T>` prop gets the setter itself, and keeps its `Update`. Everywhere else, and for a setter in a longer expression, write `setX.Invoke` yourself. Two of these are equal, so `[Memo]` works with them.
- **State that holds a delegate.** With `UseState<Func<int, int>>(…)`, `setF(x => x * 2)` is rewritten as an updater. If you meant to store that function, it fails to compile, and you write `setF.Update(_ => x => x * 2)`. React has the same ambiguity, but resolves it silently.

**Updaters must be pure and synchronous**, as in React. React runs them during the next render and may run them twice in StrictMode. Do async work first, then set the result:

```csharp
var data = await LoadAsync(id, ct);
setData(data);
```

Analyzer **CSX1302** (error) reports an `async` lambda passed as an updater.

**Stale values: analyzer CSX1303 (warning).** A plain value like `count` is the value from the last render. That's fine in an ordinary handler such as `onClick={() => setCount(count + 1)}`, so CSX1303 stays quiet there. It warns only in the three shapes where the value is likely out of date:

1. the same setter called more than once in one block with a value that reads its own state (`setCount(count + 1); setCount(count + 1);` adds 1, not 2);
2. a set that reads its own state after an `await` in the same method;
3. a set that reads its own state inside an effect or callback whose deps don't include that state, such as a timer started with `Deps.Once`.

Each warning has a fix that rewrites the call to the updater form (`setCount(c => c + 1)`). The analysis shares its data flow with the exhaustive-deps rule, CSX1003.

### 4.2 Equality

React uses `Object.is`. Fibra uses `EqualityComparer<T>.Default`: value equality for records and value types, reference equality for other classes. This applies both to skipping a state update and to comparing deps.

Analyzer **CSX1301** (warning) reports state of a mutable collection type (`List<T>`, `Dictionary<,>`, arrays) and suggests `ImmutableArray<T>`, `ImmutableList<T>` or records.

**A comparer for state.** `UseState` and `UseReducer` take an optional `IEqualityComparer<T>`, which decides whether a new value is a change. The one from the latest render is used.

```csharp
// Renders only when the content differs. ImmutableArray and ImmutableList compare by reference otherwise.
var sameContent = EqualityComparer<ImmutableArray<int>>.Create((a, b) => a.SequenceEqual(b));
var (ids, setIds) = UseState([], sameContent);

// Renders after every set, also when it's the same list with a change in it.
var (list, setList) = UseState([], StateComparer.AlwaysChanged<List<int>>());
setList(l => { l.Add(1); return l; });
```

- **A comparer of the content doesn't help with changes in place.** The old and the new value are then the same object, so they're always equal, and nothing renders. That's why CSX1301 still reports a mutable collection with a comparer, unless it's `StateComparer.AlwaysChanged`.
- **It only applies to setting that state.** Deps, `[Memo]` and contexts still use C# equality, so with a list that is changed in place, an effect with `[list]` doesn't run again, and a `[Memo]` component that gets the list doesn't render. Immutable collections have neither problem.

### 4.3 Rules of hooks, checked at compile time

A method is a hook when all of these hold:

- its name matches `Use[A-Z]*`, or is exactly `Use` (the context hook, 4.5);
- it's static and not an extension method;
- its assembly references `Fibra.Core`.

So `UseSqlServer`, `UseRouting` and other builder APIs aren't hooks. Analyzers report:

- **CSX1001** (error): hook called inside a condition, loop, `try`, lambda or local function, or after an early `return`.
- **CSX1002** (error): hook called outside a component or another hook.
- **CSX1003** (warning): a deps list that leaves out a captured local or prop (React's `exhaustive-deps`), with a code fix.

React only finds these with a lint plugin. Here they are compiler diagnostics.

### 4.4 Custom hooks

A custom hook is a static method named `Use…` in a class, in a `.csxm` or `.cs` file. It can't be a top-level function (CSX0302). It can be shipped in NuGet like any other method. Its return type can be anything, including `void`, as with `UseEffect`.

Hooks are recognized by duck typing on the name, as in React, narrowed by the conditions in 4.3. The rules of hooks key on that. An interface can't do this job. Hooks are static methods that nothing calls through an abstraction, and each has its own signature, so an interface would have nothing to declare.

```csharp
public static class Hooks {
  public static (bool on, Action toggle) UseToggle(bool initial = false) {
    var (on, setOn) = UseState(initial);
    return (on, UseCallback(() => setOn.Update(v => !v), Deps.Once));   // explicit .Update: this class may be in a .cs file
  }

  public static void UseDocumentTitle(string title) =>
    UseEffect(() => Document.Title = title, [title]);   // Document: Fibra.Browser (5.7)
}
```

### 4.5 Contexts

**A context is a type.** You declare it as a small class, and the source generator fills in the rest:

```csharp
public sealed partial class ThemeContext : Context<Theme> {
  public static Theme Default => new("light");
}
```

Providing a value uses the class as a tag:

```csharp
<ThemeContext value={theme}>
  <Toolbar/>
</ThemeContext>
```

Reading the nearest value is a hook:

```csharp
var theme = ThemeContext.Use();
```

- **Why a type.** Tags are types everywhere else (6.4), and this keeps that rule with no exception. It also reads like React 19's `<ThemeContext value={…}>`. There's no `.Provider` and no `.Consumer`: hooks replace `Consumer`.
- **The value type can be anything.** Several contexts can share one, such as `LocaleContext` and `DirectionContext` both holding a `string`. The value type doesn't have to know about Fibra, so a record from a shared library works.
- **A default is required.** `Default` is what `Use()` returns with no provider above. A context class without one is error **CSX1401**.
- **In a `.cs` file, a context class can't be nested in another class.** This is by design: nothing completes a nested one, so declare it directly in its namespace.
- **What the generator adds:** the `value` and `children` props, the component code for the provider, and `static Theme Use()`. `Use()` is a hook (4.3), with the same rules as the others.
- **Equality.** Consumers re-render when the provided value changes by C# equality (4.2). React compares by reference, so a provider that builds a new object on every render re-renders every consumer. Here, a new record with the same values re-renders nothing.

### 4.6 Transitions

A transition is an update that may take its time. While it renders, the page stays as it was and keeps working.

```csharp
var (isPending, startTransition) = UseTransition();
<button onClick={() => startTransition(() => setFilter(next))}>…</button>

// Or on the receiving side: the text box is always up to date, and the list follows.
var shown = UseDeferredValue(text);
<input value={text} onChange={e => setText(e.Target.Value)}/>
<BigList filter={shown}/>        // needs [Memo], or it renders with every key anyway
```

- **`isPending`** turns true at once, and false together with the transition's result.
- **`StartTransition(() => …)`**, without the hook, is for code outside of components.
- **Urgent updates come first.** Everything outside a transition is urgent. It interrupts a transition that is rendering, which then starts over. After 5 seconds of that, the transition renders without pauses, so it always ends.
- **State has two values** while a transition is pending: one with only the urgent updates, and one with all of them in their order. So with updaters no update is lost, whichever renders first. An updater can run once for each, one more reason why it must be pure (4.1).
- **All transitions render together.** React can finish independent ones separately. Here, one that waits for code also holds up the others.
- **Lazy code (5.11).** A transition doesn't replace content on the page with the fallback of its `<Suspense>`. The old content stays, with `isPending`, until the code is there. A `<Suspense>` that is new shows its fallback as usual.
- **Async transitions:** `startTransition.Async(async () => { … })`. `isPending` stays true until the task is done, and exceptions go to the nearest `ErrorBoundary`. State set after an `await` still belongs to the transition; React needs another `startTransition` there. Each update shows when it's rendered, not all of them at the end, which also differs from React.
  - It's a method of its own because a delegate has no overloads. `startTransition(async () => …)` would compile to `async void`, so it's error **CSX1304**, with a fix.
- **`UseSyncExternalStore`** is always urgent, also in a transition, so that components never show different values of one store.
- **Rendering must have no side effects.** A render can be thrown away before it reaches the page. State, memos and effects are taken back then. A `Ref` that a component changes while it renders isn't.
- `Root.Render`, `Culture.Set` and errors from effects are urgent.

### 4.7 Actions

An action is an async function that runs as a transition: the function in a form's `action` (5.3.1), the one given to `UseActionState`, or the one in `startTransition.Async(…)`.

```csharp
Node Rename(string name, Func<string, Task<string?>> save) {
  var (shown, show) = UseOptimistic(name);
  var (error, rename, _) = UseActionState<string?, FormData>(async (last, data) => {
    show(data.Get("name")!);
    return await save(data.Get("name")!);   // null, or what's wrong with it
  }, null);

  return <form action={rename}><h1>{shown}</h1><input name="name" defaultValue={name}/><SendButton/>{error}</form>;
}

Node SendButton() => <button disabled={UseFormStatus().IsPending}>Send</button>;
```

- **`UseActionState`** gives the action its last result. Calls wait for the one before, so results never arrive out of order. An exception goes to the nearest `ErrorBoundary`, and the calls that waited are dropped. The returned function can go to a form, or be called from code, where it needn't be in a transition as in React. The input can have any type, but the types have to be written out. For actions that don't wait for anything, use `UseReducer`.
- **`UseOptimistic`** shows an update at once, and until the action that called `show` is done. It then goes away in the same render that brings what the action set, so the action should set its state last. When the real value changes meanwhile, the updates are applied to the new one. Calling `show` without a running action throws, because nothing would end it.
- **`UseFormStatus`** looks for the form above the component, not for one that the component returns. `Data` has the fields that were submitted. It's only pending for async actions.

## 5. Runtime model

### 5.1 Core types (`Fibra.Core`, which doesn't know the browser)

- `Node`: anything renderable. It's a C# 15 `union` of the types listed in 3.4, so building a Fibra project requires the .NET 11 SDK.
  - **Why a union.** C# allows no user-defined conversion from an interface (CS0552), so an ordinary type couldn't accept `IEnumerable<Node>`. Union conversions come from the compiler and can.
  - A union is a struct, so `Node` is sealed. `Element` is one of its cases, not a subtype.
  - As a struct it isn't nullable by itself. The lowering gives a component's generated methods the return type `Node?`, so `return null;` works in a component declared as `Node`. A delegate that returns a bare `null` needs `Func<T, Node?>`.
  - A null `Element?` or `string?` converts to a null `Node?`, through conversions of its own. The union's conversion would wrap the null in a `Node`, and then `badge != null` would be true for `badge={isNew ? <Star/> : null}`. A null list is still wrapped, because lists are interfaces, but C# warns about it (CS8604).
- `Element`: an immutable record of `(ElementType type, object? key, object props, Ref? ref)`. `ElementType` is either an intrinsic tag (`string`) or a component type.
- `IComponent<TProps>`: has `static abstract Node? Render(TProps props)` (C# 11). Rendering a component is a static generic call, so there is no reflection and trimming works.
- `IDispatcher`: the hook implementation the renderer installs while it renders, like React's `ReactCurrentDispatcher`. `Fibra.State.UseState` forwards to `Dispatcher.Current`.
- `IRenderer`: `Root CreateRoot(HostContainer)` and `root.Render(Node?)`.

Components hold no state in instances. All state lives in the renderer's fibers and is reached through the dispatcher in the order the hooks are called. That is the React model.

`Fibra.Core` also has four built-in components: `Fragment` (3.2), `ErrorBoundary` (5.6), `Portal` (5.10) and `Suspense` (5.11).

### 5.2 Entry point

The entry point is an ordinary `Program.cs` with C# top-level statements. Markup isn't allowed in `.cs` files, so it creates the root element in plain C#:

```csharp
// Program.cs
using Fibra;
Fibra.Dom.CreateRoot("#app").Render(App.Create());
```

`App.Create()` is the same generated method a tag lowers to (6.3), so a root component with props takes them as named arguments: `App.Create(theme: Theme.Dark)`. `.csxm` files can't contain top-level statements (2.2), so this is the one place where you can't write `<App/>`. Allowing top-level statements in a single `Program.csxm`, as C# allows in one file per project, can be added later if people ask for it.

### 5.3 Events

- A handler can be `() => …`, `e => …`, an `async` version of either, or a method with one of those signatures. The property's type is a union:

  ```csharp
  public union Handler<E>(Action?, Action<E>?, Func<Task>?, Func<E, Task>?);

  public Handler<PointerEvent>? onClick { get; init; }
  ```

  - **How a lambda gets in.** C# doesn't convert a lambda or a method group to a union (CS1660). So on an intrinsic element, the lowering wraps every `on[A-Z]…` attribute: `onClick={x}` becomes `onClick = Html.onClick.Of(x)`. `Html.onClick` is a `HandlerOverloads<PointerEvent>`, whose `Of` has one overload per shape, plus one that takes a `Handler<PointerEvent>?` for forwarding. Overload resolution picks the shape and types `e`. A new event is one `Html` field and one property.
  - **Async handlers** bind to a `Task` overload, never to `async void`, so their exceptions are reported.
  - A literal `onClick={null}` is passed through unwrapped, because it would be ambiguous between the overloads.
  - **Component props aren't wrapped**, because the lowering can't tell which of them are handlers. Declare them with a delegate type, such as `Action onSave`. A caller that passes a lambda to a `Handler<PointerEvent>` prop writes `onPress={Html.onClick.Of(e => …)}`. Handlers that `[Rest]` collects for an HTML element (2.3) are wrapped: the generator knows every component's `[Rest]` parameter, in the project and in referenced libraries.
  - The union isn't named `EventHandler<E>`, because that clashes with `System.EventHandler<T>`.
- `MouseEvent`, `KeyboardEvent`, `ChangeEvent<TTarget>`, `FormEvent` and the rest follow React's synthetic events. Their values are copied from the browser's event, so they stay valid after an `await`. `Target` and `CurrentTarget` are the live elements, so `e.Target.Value` reads what the input holds now.
- `onClick`, `onAuxClick` and `onContextMenu` have a `PointerEvent`, where React's types say `MouseEvent`. Browsers send one, and its `PointerType` tells a finger from a mouse. It's empty for a click from the keyboard. A handler for a `MouseEvent` fits too, because a `PointerEvent` is one.
- Controlled inputs work as in React: `<input value={text} onChange={e => setText(e.Target.Value)}/>`.
- Updates are batched per event automatically, as in React 18.

#### 5.3.1 Functions as a form's action

As in React 19, `action` on a `<form>`, and `formAction` on a `<button>` or `<input>` in it, take a URL or a function:

```csharp
async Task Save(FormData data) {
  await api.SaveAsync(data.Get("name"), data.GetFile("photo"));
}

return <form action={Save}><input name="name" defaultValue={name}/><button>Save</button></form>;
```

- The function can be `() => …`, `data => …`, or an `async` version of either. As with events, the lowering wraps the value: `action={x}` becomes `action = Html.action.Of(x)`.
- `FormData` has the fields as they were on submit, with the name and value of the button that was used, so it stays valid after an `await`.
- A chosen file is a `Browser.File`. `await file.Bytes()` reads it, for example to upload it with `HttpClient`; `file.Slice(start, end).Bytes()` reads a piece. .NET's implicit usings also have a `File`, so where you name the type, add `using File = Fibra.Browser.File;`.
- `onSubmit` runs first. If it, or any other listener, prevents the default, the function doesn't run. A button's `formAction` replaces the form's `action`, also when it's a URL.
- When the function is done, and the state it set is on the page, the form is reset. Fields go back to their current `defaultValue`, `defaultChecked` or default selection, and controlled fields keep showing their state. `onReset` isn't called for this.
- An exception, also from an async function, goes to the nearest `ErrorBoundary` above the form, unlike one from an event handler (5.6). The form isn't reset then.
- An async function runs as a transition (4.6). State that it sets still shows while it runs, but isn't urgent.
- Nothing stops a second submit while an async function runs. Disable the button with `UseFormStatus` (4.7), or use `UseActionState`, where the second one waits for the first.

### 5.4 Intrinsic element catalog

This is generated C# (`Fibra.Html.DivProps` and so on), built from React's DOM type definitions (`@types/react`) by `tools/catalog`. The output is checked in, so a build doesn't need Node. That way attribute names, value types and event types match React exactly. Unknown attributes on an intrinsic element are a compile error, **CSX0201**, which suggests the attribute that was probably meant (`className` for `class`). `data-*` and `aria-*` are always allowed.

### 5.5 HTML safety

- **Text is always escaped.** Text children and attribute values are set as text and attributes, never parsed as HTML, so a string with `<script>` in it shows as those characters.
- **Raw HTML** goes only through React's escape hatch, `dangerouslySetInnerHTML={new() { __html = html }}`. Each use is warning **CSX0202**, so it can be reviewed.
- **`javascript:` URLs** in `href`, `src`, `action` and `formAction` are blocked at runtime, as React 19 does: the renderer refuses the value and logs an error. A constant `javascript:` URL is compile error **CSX0203**.

### 5.6 Error boundaries

React only offers error boundaries as class components, and Fibra has no classes, so Fibra has a built-in `ErrorBoundary` component:

```csharp
<ErrorBoundary
    fallback={(error, reset) => <ErrorPanel error={error} onRetry={reset}/>}
    onError={ex => Log(ex)}>
  <Orders/>
</ErrorBoundary>
```

- `fallback` is a `Func<Exception, Action, Node>`. It gets the exception, plus a `reset` action that renders the children again.
- `onError` (optional) is for logging. It runs once per caught exception.
- **What it catches**, as in React: exceptions thrown while children render, in their effects and cleanups, and in form actions (5.3.1). Fibra also routes exceptions from the async `UseEffect` overloads (4.1) to the nearest boundary. React loses those.
- **Not from cancelled effects.** When the deps changed or the component is gone, an exception from its async effect says nothing about the page that shows now. An `OperationCanceledException` is ignored, and others go to `UnhandledError` and the console, without changing the page.
- **What it doesn't catch**, as in React: exceptions in event handlers. They go to the root's `UnhandledError` event and the browser console.
- With no boundary above, the root unmounts, as in React, and the exception goes to `UnhandledError`.

### 5.7 Browser APIs (`Fibra.Browser`)

- Typed C# bindings for the browser, generated from TypeScript's DOM type definitions (`lib.dom.d.ts`): `Window`, `Document`, `Location`, `History`, storage, the console, `Navigator`, timers, the clipboard, `Document.Fonts`, and observers such as `ResizeObserver` and `IntersectionObserver`.
- C# naming: `Document.Title`, `Window.LocalStorage.GetItem("key")`.
- Calls go through `[JSImport]`.
- Element refs are typed: `UseRef<HtmlInputElement>()`, then `inputRef.Current?.Focus()`.
- `Fibra.Sdk` adds `Fibra.Browser` to the global usings.
- **Listeners:** `Window.Listen`, `Document.Listen` and `Listen` on an element or another object return the action that removes the listener. A lambda with a typed parameter gets a typed event: `Window.Listen("keydown", (KeyboardEvent e) => …)`. `new() { Capture = true, Once = true, Passive = false }` as the last argument sets the browser's options.
- `Window.RequestAnimationFrame(time => …)` gets the time of the frame.
- `element.Dataset["userId"]` is the attribute `data-user-id`.
- SVG elements are `SvgElement`. For measuring text, use `text.Current?.As<SvgTextContentElement>().GetComputedTextLength()`.
- For what the bindings don't cover, `Handle` on every object has `Get`, `Set` and `Call`. `Js.New("Intl.NumberFormat", "de", Js.Object(("style", "percent")))` is JavaScript's `new` with an options object. `null` is JavaScript's `null`; `Js.Undefined` is `undefined`, such as for an argument that is left out before another one: `Call("toLocaleString", Js.Undefined, options)`. An app can also write its own `[JSImport]`.

### 5.8 Culture

- At startup, `Fibra.Dom` sets `CultureInfo.CurrentCulture` from the browser's `navigator.language`. An app can change it with `Fibra.Culture.Set("de-DE")`, which re-renders the tree.
- Number formatting in text children (3.4) uses this culture.
- .NET downloads one file of ICU data at startup, chosen by the browser's language. `Set` with a culture outside that file succeeds, but formats like another culture. Apps that switch cultures set `BlazorWebAssemblyLoadAllGlobalizationData`, which downloads all of the data, for about 50 languages.
- **Possible later: download a culture's data when switching to it.** A prototype worked for numbers, currencies and dates. Loading .NET's other ICU files after startup doesn't work, because each has its own `pool.res`, and ICU uses only the first. So a build step has to split the complete `icudt.dat` into a base file (`BlazorIcuDataFileName`) and one file per language, 16 KB for Polish. The host then passes a file to the runtime's `wasm_load_icu_data`, which isn't a documented API, before .NET first uses the culture.

### 5.9 Async data and Suspense for data (later, not v1)

In v1, components load data in an async effect (4.1) and keep it in state. Suspending while data loads (the nearest `<Suspense>` shows its fallback) comes later (section 12). Transitions (4.6) are ready for it: they already keep the old content while code loads.

**The constraint.** A component renders many times. Without caching, every render would start the request again, so the running task must be cached in the component's fiber and keyed by its inputs. React has the same problem: its `use(promise)` also needs the promise cached.

**`Create` stays synchronous.** It only builds the element; the renderer runs the component later (6.3). Async belongs to rendering, not to `Create`.

Two options, to choose between when this work starts:

1. **A hook (preferred):**
   ```csharp
   var orders = UseTask(ct => Api.GetOrdersAsync(customerId, ct), [customerId]);
   ```
   - It suspends until the task finishes, starts again when the deps change, and cancels the old task.
   - Caching is explicit through deps, which C# developers already know from `UseEffect`, and it fits the other hooks.
2. **Async components:**
   ```csharp
   async Task<Node> Orders(int customerId) { var orders = await …; return <ul>…</ul>; }
   ```
   - This reads naturally, but the renderer has to cache the task per fiber, keyed by props, and that caching can't be seen in the code.
   - React itself has no async components on the client.

### 5.10 Portals

Modals, tooltips and dropdowns need to render into a different DOM node, such as the end of `<body>`, while staying part of the component tree. Fibra has a built-in `Portal`, the counterpart of React's `createPortal`:

```csharp
<Portal target={Document.Body}>
  <Modal onClose={close}/>
</Portal>
```

- `target` is a `Fibra.Browser` element (5.7).
- The children stay in the component tree. They read contexts from their component ancestors, are caught by error boundaries above the portal, and their events bubble through the component tree, not the DOM tree, as in React.
- When the portal unmounts, its children are removed from `target`.

### 5.11 Lazy loading code: `[Lazy]` and `<Suspense>`

**Built.**

Code splitting matters even more than in React: a .NET WebAssembly app downloads all its assemblies at startup unless some are loaded lazily.

```csharp
// In the Reports project
[Lazy] public Node ReportsPage(DateOnly from, DateOnly to) => …

// In the app
<Suspense fallback={<Spinner/>}>
  <ReportsPage from={start} to={end}/>
</Suspense>
```

- **Lazy loading works per assembly.** .NET WebAssembly loads code an assembly at a time, so `[Lazy]` components live in their own project. They must be `public`, or it's error **CSX0312**. In the app's own project, `[Lazy]` has no effect, and gives warning **CSX0313**, unless the app is split when it's published (see below). An app that references that project loads its assembly the first time one of its `[Lazy]` components renders.
- **Proxies.** For each `[Lazy]` component, the generator creates a proxy with the same `Create` signature in the referencing app. The app's code refers only to the proxy, so nothing forces the lazy assembly to load early.
  - The proxy's `Create` is in the app, so the component's prop types must come from assemblies that load at startup. A prop type defined in the lazy assembly itself is error **CSX0309**.
  - Using any other type from a lazy assembly in the app's code would load the assembly at startup. It's error **CSX0310**. Test projects can use them, because they don't run in a browser.
- **What loads with them.** `Fibra.Sdk` takes the lazy assemblies out of the startup download, and so also what only they need: projects, packages and parts of .NET. These load together with the first component that needs them, and so do the styles of all these libraries (5.12).
  - What the app uses too, itself or through another library, stays at startup. The compiled app decides that, so a package that the project only refers to doesn't count.
  - An assembly that code only finds by reflection must be used by the app, or it isn't there until a lazy component loads it.
- **Loading.** The first render loads the assembly through the .NET WebAssembly runtime's lazy assembly loading, the mechanism Blazor's lazy loading uses: the `BlazorWebAssemblyLazyLoad` items at build time, and `INTERNAL.loadLazyAssembly` at run time. Which files belong together is in the app's boot file, as environment variables named `FIBRA_LAZY_` and the assembly (`Fibra.Lazy.targets`).
- **`<Suspense fallback={…}>`** is a built-in component. While any lazy component below it is loading, the nearest `Suspense` shows its fallback instead of its children. Without a `Suspense` above, the page stays as it was until the code arrives (empty, on the first render). The runtime logs a warning about that during development (3.4), even if the code is there already.
- **Failures.** If the code fails to load, the error goes to the nearest `ErrorBoundary` (5.6). Its `reset` tries the load again.
- **Preloading.** Each lazy component gets a generated `ReportsPage.Preload()`, which starts the download early, for example when the pointer moves over a link.
- **Data.** Suspense for data is separate and comes later (5.9). This section is only about loading code.

#### Experimental: `[Lazy]` in the app's own project

Off by default, and it may change or go away. An app turns it on in its project file:

```xml
<FibraExperimentalSplitting>true</FibraExperimentalSplitting>
```

`[Lazy]` then works on the app's own components, which needn't be `public`. Builds stay one assembly. Publishing takes the app apart, after trimming:

- **The parts.** What only one lazy component needs goes into an assembly of its own, `lazy.` and the component's full name. What several need goes into `lazy.shared`, and the rest stays in the app. The class of a `.resx` file stays too, because it looks for its texts in its own assembly.
- **The component.** Its props and `Create` stay in the app, and its body is in a separate class (`ComponentWriter.Splitting.cs`). `Preload()`, `<Suspense>` and failures work as with a library.
- **One calculation.** To Fibra, the parts are libraries (`FindLazyAssemblies`). So an app can have both kinds, and a package that both need loads with whichever comes first.
- **How.** `SplitApp` in `Fibra.Build` writes a copy of the app's assembly for each part with Mono.Cecil, and removes what belongs to the others. What's left becomes public, because assemblies can't see each other's internals.
- **Without trimming, or with AOT,** nothing is split, and the build says so. The app still works.

What it doesn't do:

- **Styles** of the app all load at startup.
- **A `JsonSerializerContext`** can't be split. One for the whole app keeps all its types at startup.
- **Reflection.** Code that looks for the app's types by name doesn't find those that moved, and what was internal is public.
- **Stack traces** from the parts have no line numbers.
- **The shared part** brings its packages to every component that needs any of it.
- It can break with a new .NET SDK. The publish step only takes assemblies that the build had, so `Fibra.Splitting.targets` says that it had the parts.

In a real game with four lazy pages, the app's own part of the first download went from 910 KB to 387 KB. Splitting it by hand into three projects gave 301 KB, because that also split the styles and the JSON context.

### 5.12 Styles: CSS files next to components

**Built.** The model is CSS Modules.

```css
/* TodoItem.module.css, next to TodoItem.csxm */
.TodoItem { display: flex; &.is-done span { text-decoration: line-through; } }
```

```csharp
<li className={todo.IsDone ? $"{TodoItemStyles.TodoItem} {TodoItemStyles.IsDone}" : TodoItemStyles.TodoItem}>
```

- **Constants.** For each `.module.css` file, the generator writes an `internal static class` in the folder's namespace: the file's name in PascalCase plus `Styles`. Each class name is a `const string` in it, also in PascalCase. So there's no import: other folders need a `using`, and `using styles = App.Pages.HomeStyles;` gives a short name. A misspelled class is an ordinary C# error.
- **Unique names.** Each class name in the file gets a suffix, a hash of the assembly's name and the file's path in the project (`TodoItem_ix34zm`). The constants have the same one. Element selectors, ids and the names of keyframes stay as they are, so `li { … }` still applies to the whole page.
- **`:global(.name)`** keeps the names inside it, for classes that other code sets. Without parentheses it's error **CSX0402**.
- Two class names that would get the same constant, such as `is-done` and `isDone`, are error **CSX0401**. So is a class with the same constant as the file's class itself.
- **Other `.css` files** next to components are bundled unchanged, for global styles. Those in `wwwroot` aren't bundled.
- **Every file is included**, whether or not a component uses it.
- **The bundle.** A page loads one file, `{PackageId}.styles.css`, with a `<link>` in its `index.html`. It imports one bundle for each library, from a project or a package. Files are in alphabetical order, so a style shouldn't depend on coming after one from another file.
- The .NET SDK does the bundling, with what it has for Blazor's CSS isolation. `Fibra.Sdk` adds that to libraries, and a task in `Fibra.Build` writes the renamed files in place of Blazor's scoped ones. This relies on targets inside the SDK that aren't documented (`Fibra.Css.targets`).
- The CSS of a library that loads on demand (5.11) isn't in the app's file. It's added to the page before its first component shows, after the app's own styles.

### 5.13 Routing: `Fibra.Router`

An optional package, released with the other Fibra packages at the same version. The app template includes it.

```csharp
Node App() => <Router><nav><Link to="/orders">Orders</Link></nav><CurrentPage/></Router>;

Node CurrentPage() => Routing.UseAddress().Segments switch {
  [] => <HomePage/>,
  ["orders"] => <OrdersPage/>,
  ["orders", var id] => <OrderPage id={id}/>,
  _ => <NotFoundPage/>
};
```

- **Why a package:** `Fibra.Core` doesn't know the browser, and `Fibra.Dom` is the renderer, which component libraries don't reference. A library can have links by referencing only the router. Apps without pages don't need it, and another router can take its place, because ours only uses public API.
- **No route table.** Matching is a C# `switch` on `Address.Segments`, the parts of the path without escapes. A table would let the router preload pages and their data, but a `switch` passes typed props and needs nothing new. If many apps want a table, someone can write another router, or put a table on top of this one: it's all public API.
- **No `Outlet`.** The page appears where the component with the `switch` is. A layout that several pages share is a component with `children`. It keeps its state while its pages change, because it stays in the same place in the tree:

  ```csharp
  ["orders"] => <OrdersLayout><OrderList/></OrdersLayout>,
  ["orders", var id] => <OrdersLayout><OrderPage key={id} id={id}/></OrdersLayout>,
  ```

  `key={id}` gives each order a page with a state of its own. Without it, going from one order to another keeps the state.
- **`Address`** also has `Path`, `Query["page"]`, `Query.GetAll("tag")` and `Hash`. `address.WithQuery("page", "2")` is the same page with one value changed.
- **`<Link to="…">`** is an ordinary `<a>`. The app handles a plain click. The browser handles the rest: Ctrl+click, `target`, `download`, and links out of the app. It has `aria-current="page"` while its page is shown. For that, a query value that the link doesn't mention makes no difference.
- **`Routing.UseNavigation()`** gives `To(address)`, `Back()`, `Forward()` and `CanGoBack`. `To` throws for an address outside of the app, so one from a query string can't lead to another site or run a script.
- **`CanGoBack`** says whether `Back()` stays in the app. If not, a page's own back button can go to a fixed page instead. It's right after a reload too, because each history entry stores its position. It's `false` after a full page load through an ordinary link, even one from the app. There's no `CanGoForward`, because browsers don't say when the entries ahead are gone.
- **Addresses** start at the app's root with `/`, or are relative to the current address, such as `?page=2`. `replace` adds no entry to the browser's history.
- **The app's root** comes from `<base href="/shop/">` in `index.html`, and is `/` without one. The element is needed in either case: without it, `main.js` isn't found when `/orders/5` is opened directly. The server has to answer such addresses with `index.html`. The dev server of `dotnet run` does.
- **Scrolling.** A new page starts at the top, or at the element that the hash names. Back, forward and reload return to the old position. `keepScroll` leaves it alone. The router does this itself, because the browser would scroll before the page has rendered. It scrolls once, so on a page that loads its data later, the old position may not exist yet.
- **State.** The address lives in a context, not in static fields. Then a test can start at any address, by setting `Window.Location.Href` before it renders. The history entry's state holds its position in the app, and a key for the scroll position.
- **Possible later:** asking before leaving a page with unsaved changes, moving the focus or announcing the new page to screen readers, and restoring the position once data has loaded.

## 6. Compilation

### 6.1 Pipeline

```
.csxm file ──► Fibra.Compiler.Parser ──► CSX syntax tree ──► Lowering ──► C# text + source map
                (C# tokens from the Roslyn lexer,                       │
                 a markup parser that recovers from errors)             ▼
                                                    Roslyn compilation (with #line maps)
                                                         │
                                                         ▼
                                               IL, run by .NET WebAssembly
```

- **The parser.** It doesn't fork Roslyn. It walks the file using Roslyn's own lexer (`SyntaxFactory.ParseToken` on each token), so string literals, raw strings, interpolated strings, comments and preprocessor lines are handled correctly. It switches to markup mode by the rules in 3.1, and back to C# for `{…}` holes by brace matching on Roslyn tokens.
- **Error recovery is required.** Half-typed markup (`<Gree`, an attribute without a closing quote, a missing close tag) must still produce a tree and lowered C#. Otherwise IntelliSense stops working for the rest of the file while you type.
- **Lowering** emits plain C#, plus a source map that pairs each `.csxm` span with its generated span and a kind: *exact* (user code copied through) or *synthesized* (generated around a `.csxm` token).

### 6.2 Build integration

- **`Fibra.Sdk`** is an MSBuild SDK and NuGet package. An app uses `<Project Sdk="Fibra.Sdk/1.0.0">`, which builds on `Microsoft.NET.Sdk.WebAssembly` and brings in `Fibra.Dom`. A library uses `Microsoft.NET.Sdk` with a `PackageReference` to `Fibra.Sdk`. It:
  - adds `**/*.csxm` as `AdditionalFiles`, and compiles again when one is deleted or renamed, which the .NET SDK alone doesn't notice;
  - bundles the `.css` files next to components (5.12);
  - adds the incremental source generator `Fibra.Generator`, which runs the lowering, and the `Fibra.Analyzers`;
  - adds the global usings (`Fibra`, `Fibra.Browser`, `static Fibra.State`, `static Fibra.FormHooks`);
  - leaves the assemblies with `[Lazy]` components, and what only they need, out of the startup download (5.11);
  - embeds the `.csxm` files in the PDB, and packs the PDB with the library (8).
- The generated code carries **C# 10 enhanced `#line` directives** (`#line (l,c)-(l,c) offset "Counter.csxm"`), as the Razor compiler does. That gets us, without extra work:
  - `dotnet build` errors and warnings that point at the `.csxm` line and column;
  - breakpoints and stepping in `.csxm` files when debugging WebAssembly;
  - stack traces that name `.csxm` lines.

### 6.3 Lowering, worked example

`Counter.csxm` (the example from your request):

```csharp
using static Fibra.State;

Node Counter() {
  var (count, setCount) = UseState(0);

  return (
    <div>
      <h3>Counter</h3>
      <p>Current count: {count}</p>
      <button onClick={() => setCount(count + 1)}>Click me</button>
    </div>
  );
}
```

Lowers to (simplified; the `#line` directives are shown for one span only):

```csharp
// <auto-generated/>
#nullable enable
using static Fibra.State;
namespace MyApp;

[global::Fibra.Component("Counter.csxm")]
public sealed partial class Counter : global::Fibra.IComponent<Counter.Props>
{
    public sealed record Props() : global::Fibra.PropsBase;

    public static global::Fibra.Node? Render(Props props) => Body();

    private static global::Fibra.Node? Body()
    {
#line (4,3)-(4,39) 3 "Counter.csxm"
        var (count, setCount) = UseState(0);
#line hidden
        return global::Fibra.Html.div(null,
            global::Fibra.Html.h3(null, "Counter"),
            global::Fibra.Html.p(null, "Current count: ", global::Fibra.Html.Child(
#line (9,26)-(9,31) 26 "Counter.csxm"
                count
#line hidden
            )),
            global::Fibra.Html.button(new() { onClick = global::Fibra.Html.onClick.Of(
#line (10,24)-(10,49) 24 "Counter.csxm"
                () => setCount(count + 1)
#line hidden
            ) }, "Click me"));
    }
}
```

A component with props:

```csharp
<Greeting name={user.Name} age={30}>Hi</Greeting>
```

lowers to

```csharp
global::Greeting.Create(name: user.Name, age: 30, children: ["Hi"], key: null)
```

**Each tag lowers to a generated static `Create` method.** Its parameters copy the component's parameter names and types, plus `key`. It builds the `Props` and returns the `Element`. It doesn't run the component; rendering happens later, in the renderer.

- `Greeting.Props` is still generated, as a record of the props. Optional props are optional in `Create`, but their defaults are applied inside the component (2.3): in `Create` such a prop has the type `Optional<int>`, and `Props` returns the default when it wasn't set.
- A second method, `CreateFrom(props, key)`, takes a whole `Props` value. A spread lowers to it: `<Greeting {...p} age={30}/>` becomes `Greeting.CreateFrom(p with { age = 30 })`. `Props` has two hidden methods for the other places of a spread: `p.__Under(age: 30)` fills in what `p` doesn't set, and `q.__Over(p)` puts one `Props` over another.
- **Why a method and not the `Props` constructor:** C# infers type arguments for generic methods but never for constructors. With a method, a generic component's type arguments are inferred from its props:

  ```csharp
  Node List<T>(IReadOnlyList<T> items, Func<T, Node> renderItem) => …

  <List items={orders} renderItem={o => <li>{o.Name}</li>}/>
  // lowers to List.Create(items: orders, renderItem: o => …), with T = Order inferred
  ```

  A static method on the generic type `List<T>` would still need `T` spelled out. So for a generic component, `Create` goes on a generated non-generic class of the same name. C# allows `List` and `List<T>` side by side, because they differ in arity. Explicit type arguments still work: `<List<Order> …>` lowers to `List.Create<Order>(…)`.

### 6.4 Rule: lower for the tooling

Each markup construct lowers to the C# construct whose Roslyn behavior is the one we want in the editor and in error messages:

| `.csxm` construct | Lowered to | What Roslyn then does for us |
|---|---|---|
| `<Greeting` tag name | the type reference `Greeting` in `Greeting.Create(…)` | go to definition, hover, find references, rename |
| attribute `name=` | the named argument `name:` in `Create` | completes prop names; reports a missing required prop (CS7036) or an unknown prop (CS1739); infers a generic component's type arguments |
| attribute collected by `[Rest]` | a property in the rest parameter's object initializer | completes and checks it against the rest type, alongside the declared props |
| attribute value `{expr}` | that argument's expression, an exact span | type checking (CS1503 "cannot convert int to string") right on the value |
| intrinsic attribute | a property in an object initializer | completes and checks DOM attributes |
| event attribute on an intrinsic element | `onClick = Html.onClick.Of(expr)` (5.3) | overload resolution picks the handler's shape and types `e`, with completion inside the lambda |
| child `{expr}` | `Html.Child(expr)`, a call and not a cast, because a cast from `object` to `Node` compiles and then fails at runtime | a type you can't render is CS1503 on the expression; a ternary gets `Node?` as its target type |
| `<button` close tag | a synthesized span that maps to the open tag | rename updates both tags |
| `setX(c => …)` on a tracked `UseState` setter (4.1) | `setX.Update(c => …)`, with `.Update` synthesized and the lambda an exact span | the lambda's parameter is typed as the state, with completion; go to definition on `setX` still lands on the deconstruction |

## 7. The renderer (`Fibra.Dom`)

- A C# reconciler on the React design: a fiber tree, keyed diffing of children, hooks stored on each fiber, and render and commit phases. Updates are batched.
- **Urgent updates** render synchronously. **Transitions** (4.6) render in slices of 5 ms. Between them the browser handles input and paints. The commit is never split, because half of one would show.
- **Fibers are changed in place**, also by a transition. Before its first change to an object, a transition saves the old state in a `Journal`. When the app's code runs between slices, in an event handler for example, the old and the new state are exchanged first, so the code sees the page as it is. An urgent update puts the old state back for good. React keeps two trees instead. This way urgent rendering, which most apps do nearly always, stays simple and only pays for checking whether there's a journal. That check reads an ordinary static field first, because a `[ThreadStatic]` one took about 10% of the time to render 4,000 small components in WebAssembly. Now the check is too small to measure.
- Runs on .NET `browser-wasm` and talks to the page through `System.Runtime.InteropServices.JavaScript` (`[JSImport]`/`[JSExport]`). **It doesn't use any Blazor package or Blazor's JavaScript.**
- The commit phase writes DOM operations (create, set attribute, insert, remove, set text) into one binary buffer. A JavaScript host of about 300 lines applies the buffer in a single interop call per commit.
- Events are delegated: one listener per event type on the root, sent to .NET by handler id, as React does.

## 8. NuGet component libraries

- A library is a class library that uses `Fibra.Sdk`. Components are `internal` unless marked `public` (2.3). Public components compile to public types that implement `IComponent<TProps>` and carry `[Fibra.Component]`.
- Consumers do this:
  ```xml
  <PackageReference Include="Acme.Ui" Version="2.1.0" />
  ```
  ```csharp
  using Acme.Ui;
  Node Page() => <Card title="Hi"><Button onClick={Save}>Save</Button></Card>;
  ```
  Lookup is ordinary C# lookup, so aliases (`using Ui = Acme.Ui;` then `<Ui.Card>`), name conflicts and ambiguities behave and are reported as they are in C#.
- CSS next to the components reaches the app's bundle by itself (5.12). Other CSS and JavaScript ship as static web assets.
- Packages that aren't UI (JSON, validation, HTTP clients) just work, within the limits of WebAssembly: trimming, threads, sockets. `Fibra.Sdk` passes on the trim analyzer's warnings for packages that aren't trim-safe.
- Go to definition on a package component opens the original `.csxm` file. `Fibra.Sdk` embeds the library's `.csxm` files in its PDB and packs the PDB next to the DLL, so this needs no symbol server. The language server tries, in this order:
  1. the file itself, on the computer that built the package;
  2. the source embedded in the PDB;
  3. Source Link, over `https`. This is what `.cs` files usually need;
  4. decompiled C# (ICSharpCode.Decompiler).

  It only shows a file whose hash matches the one in the PDB. Copies are read-only files in the temp folder.

## 9. Editor support

### 9.1 Architecture

A dedicated language server, `Fibra.LanguageServer` (LSP, .NET), works the way the Vue and Svelte tools do: it maps the file to code a mature language server already understands.

```
Editor ──LSP──► Fibra.LanguageServer
                 ├─ CSX parser and lowering (the same library as the generator, in process)
                 ├─ Roslyn workspace (MSBuildWorkspace) for each project
                 │    .csxm files enter it as lowered documents, and the generator is turned off there
                 └─ Position mapper (source map, both ways)
```

- On each edit, the server parses and lowers the `.csxm` file and swaps the document text in the workspace. It doesn't wait for the source generator, so typing stays fast.
- The server reads `.cs` files from disk, so it sees changes in them once they're saved.
- Requests at a `.csxm` position are mapped to the generated position, answered with Roslyn's feature APIs (`CompletionService`, `QuickInfoService`, `SymbolFinder`, `Renamer`, `Classifier`, code fixes), and the results are mapped back. Generated locations that come from another `.csxm` file map back to that file.
- Questions only about markup, which Roslyn can't answer, are handled by the server itself:
  - tag-name completion after `<`: intrinsic elements plus the `IComponent` types in scope, found through Roslyn's `LookupSymbols`;
  - auto-closing tags, matching-tag highlighting, Emmet expansion (9.2.1), and folding of markup.

### 9.2 Feature matrix

| Feature | How |
|---|---|
| Completion in C# code | mapped to Roslyn |
| Completion of prop names | the server: the parameters of the component's `Create`, or the properties of the HTML element's props type, that the tag doesn't have yet |
| Completion of tags | the server (9.1) |
| Using directives | the server. Completion also offers components and C# types from namespaces that aren't imported, and adds the directive. If the short name means something else there, it writes the full name instead. Types are offered from the first letter on |
| Quick fix | the server: "using X;" for a component, type, attribute or extension method that isn't found (CS0103, CS0246, CS1061), one for each namespace that has it |
| Emmet | the server (9.2.1) |
| Hover | Roslyn quick info. On a tag, the component signature and XML docs |
| Go to definition and find references | Roslyn, mapped back to `.csxm`; for packages, see section 8. The definition of a style constant (5.12) is the first use of its class in the CSS file |
| Rename | the server, from Roslyn's references. A component or prop is several C# symbols (6.3), which are renamed as one; both tags of an element are renamed |
| Diagnostics | parser errors (CSX0xxx) + mapped Roslyn errors (CSxxxx) + analyzers (CSX1xxx and up) |
| Semantic coloring | the Roslyn classifier for C# spans, the server for markup |
| Formatting | the server formats markup; C# goes through Roslyn's formatter, with a placeholder for each element (9.6) |
| Debugging | `#line` maps (6.2) |

#### 9.2.1 Emmet abbreviations

`ul.list>li*3` is offered as a completion that expands to the elements, with stops to fill in. The syntax is Emmet's: `>`, `+`, `^`, `*`, `(…)`, `.class`, `#id`, `[attributes]`, `{text}`, `$` for numbers, and names that are left out (`ul>.x` is an `li`). There's no `lorem`, and there are no shorthands such as `input:email`.

- What comes out is CSX: `className` and `htmlFor`, `<br/>`, and `[onClick={Save}]` for an expression. Components work like elements: `Card[title=x]>p`.
- A class that's in the component's CSS file (5.12) becomes its constant: `li.is-done` in `TodoItem.csxm` is `<li className={TodoItemStyles.IsDone}>`.
- Every name has to be an HTML or SVG element, or a component in scope. Otherwise nothing is offered.
- Between tags, the abbreviation has to be the only text on its line, so that words in a sentence don't expand. In C#, it has to be where a value goes, and be more than a name: `return ul>li`, not `return ul`. Nothing is offered if it starts with a variable, as in `a>b`. Several elements get a fragment there.

### 9.3 Editors

- **VS Code**: the extension `fibra-vscode`, with a TextMate grammar for coloring before the server starts. It runs alongside C# Dev Kit, which keeps handling `.cs` files.
- **Visual Studio**: an LSP client extension (`ILanguageClient`) with the same server and the same grammar. Visual Studio does a few things in its own way:
  - The server recognizes it by `_vs_supportsVisualStudioExtensions`. It then offers close tags through `_vs_onAutoInsert`, and indents snippets itself.
  - Visual Studio finds an included grammar only in the same folder, so the extension brings a copy of the C# one.
  - It has no indentation settings for a language that it doesn't know. The extension takes them from the file, and an `.editorconfig` wins.
- **Rider**: the plugin in `editors/rider`, through Rider's LSP support. It reads the grammar and the brackets from the files of the VS Code extension. Rider's LSP client has no linked editing, so the plugin itself keeps the two tag names of an element the same.

The server asks the editor to watch the files it reads from disk (`client/registerCapability`), so the extensions don't each have a list of them.

**Duplicate diagnostics.** C# Dev Kit and Visual Studio also run the source generator, so `.cs` files can see the components. If the generator emitted full component bodies there, Roslyn would report each error in them through the `#line` maps, a second time next to our server's copy. So:

- in design-time builds (the IDE's builds, recognized by the `DesignTimeBuild` property), the generator emits **signatures only**: component types, `Props` records, and `Render` methods whose bodies just throw. `.cs` files can still use every component, and no user code is compiled twice;
- our language server is the only source of diagnostics for `.csxm` files in the editor;
- real builds (`dotnet build`, the build in the IDE) emit full bodies, as before.

**Known limitation: refactoring from `.cs` files.** A rename or find references started in a `.cs` file runs in C# Dev Kit or Visual Studio, which see only the generated signatures. They won't update or list usages in `.csxm` files. Started in a `.csxm` file, both work across all files. A full fix needs CSX built into Roslyn itself, as Razor did ("cohosting"). That's later work.

### 9.4 Diagnostic quality

- `dotnet build` and the editor report the **same** diagnostics, because they come from the same lowering and the same `#line` maps.
- Roslyn can't reword its own errors: a `DiagnosticSuppressor` can't suppress errors, and a generator can't see compiled output. So:
  - the lowering is shaped so Roslyn's own messages already read well (6.4);
  - the language server shows a CSX wording for the most common ones, for example CS7036 becomes "`<Greeting>` is missing the required prop `name`", with the Roslyn code still visible;
  - the MSBuild logger `Fibra.Logger` gives the same wording on the command line. A NuGet package can't add a logger to `dotnet build` by itself, so the `dotnet new fibra` templates add a `Directory.Build.rsp` that turns it on, and the logger's DLL in `.fibra/`: MSBuild loads loggers before it restores packages, and stops if one is missing. The DLL is small and has no wording in it. It passes MSBuild's own console output through, and asks `Fibra.Compiler` in the project's `Fibra.Sdk` about each error in a `.csxm` file, so a new `Fibra.Sdk` brings its new wording along. Projects without these two files get Roslyn's wording on the command line, plus the CSX wording in the editor.
- Every CSX diagnostic has a documented code, a help link and, where it makes sense, a code fix. The fixes for C# (CSX1003, CSX1004, CSX1301, CSX1303, CSX1304, and an updater passed to a setter from a prop) are in `Fibra.CodeFixes`, which is in the `Fibra.Sdk` package, so they work in `.cs` files too. For `.csxm` files, the language server runs them on the lowered code and maps the changes back. It adds the fixes for markup (CSX0009, CSX0201, CSX0311 and CSX1201), and for missing using directives.

### 9.5 Diagnostic codes

| Range | Area |
|---|---|
| CSX0001–0199 | markup syntax: unclosed tag, mismatched close tag, bad attribute, markup after a cast |
| CSX0200–0299 | intrinsic elements and HTML safety: unknown element or attribute, raw HTML, `javascript:` URLs |
| CSX0300–0399 | top-level declarations: a component name that starts lowercase, a top-level function that doesn't return `Node`, a reserved prop name, name clashes |
| CSX0400–0499 | `.module.css` files: names that clash, a bare `:global` |
| CSX1000–1099 | rules of hooks |
| CSX1200–1299 | keys and lists |
| CSX1300–1399 | state and immutability |
| CSX1400–1499 | contexts |

### 9.6 Formatting

- **Only whitespace changes, and line breaks in markup stay where they are.** Long tags aren't wrapped. The server checks that the result has the same other characters and lowers to the same code; if not, it changes nothing. A file with syntax errors isn't formatted.
- **Children** are one step deeper than the line their element starts on, and so is markup on its own line after `(` or `=>`.
- **Attributes** on lines of their own line up with the first one. When that's on a new line too, they're one step deeper than the element.
- **Within a tag**, there's one space between attributes, and none around `=` or before `>`. `<p/>` and `<p />` both stay.
- **Braces in C#**, on the same line or the next, follow `csharp_new_line_before_open_brace` in `.editorconfig`, from a section that applies to `.cs` files. Without it, they follow what the file mostly does. Indentation comes from a section for `.csxm` files in `.editorconfig`, or else from the editor.

## 10. Testing (`Fibra.Testing`)

Renders components without a browser, with an API like React Testing Library:

```csharp
var screen = Render(<Counter/>);
screen.GetByRole("button", name: "Click me").Click();
Assert.Equal("Current count: 1", screen.GetByText(t => t.StartsWith("Current")).Text);
```

Tests are `.csxm` files in any xUnit, NUnit or MSTest project that uses `Fibra.Sdk` and `Fibra.Testing`.

- **The renderer is the real one.** `Fibra.Dom` commits to a page in memory instead of a browser's, and gets its events from there. `Fibra.Browser` works on the same page: storage, location, history, timers, refs.
- **Actions do what the browser does.** `Click()` also moves the focus, checks a checkbox, follows a `#` link, or validates and submits a form. `Type()` sends each key. A handler can prevent it, as on a real page.
- **The app only runs inside calls to the screen.** Each query and action first runs what's waiting: renders, effects, code after an `await`, due timers. The app never runs at the same time as the test, and there's no `act()` to remember. `FindBy…` and `WaitFor` wait for what takes longer.
- **Exceptions that the app doesn't catch** are thrown from the call that ran the code.
- **Hidden elements aren't found**, except by test id. This is stricter than React Testing Library, which only skips them by role.
- **Each screen is a page of its own**, so tests can run in parallel. The exception is `Culture.Set`, which is for the whole process.
- **Not simulated:** layout (every size is 0) and CSS files. HTML from `dangerouslySetInnerHTML` is kept as text, and queries don't look into it. A browser function that the page lacks throws `NotSupportedException`; `screen.Stub("navigator.share", …)` adds it.

## 11. Repository layout

```
src/
  Fibra.Core/          Node, Element, IComponent, the hooks API, IDispatcher, IRenderer
  Fibra.Html/          generated intrinsic element catalog
  Fibra.Compiler/      parser, lowering, source maps
  Fibra.Browser/       generated browser API bindings (5.7)
  Fibra.Build/         MSBuild tasks: find the lazy assemblies (5.11), write the CSS (5.12)
  Fibra.Generator/     incremental source generator (wraps Fibra.Compiler)
  Fibra.Analyzers/     CSX1xxx rules
  Fibra.CodeFixes/     fixes for them, apart because the compiler can't load Roslyn's Workspaces
  Fibra.Dom/           reconciler and WebAssembly DOM host (+ js/host.ts)
  Fibra.Router/        pages and links (5.13)
  Fibra.Testing/       in-memory renderer and queries
  Fibra.Sdk/           MSBuild SDK: props, targets
  Fibra.Logger/        MSBuild logger with the CSX wording (9.4)
  Fibra.Templates/     templates for dotnet new
  Fibra.LanguageServer/
tools/
  catalog/             generates Fibra.Html and Fibra.Browser from the TypeScript definitions
editors/
  vscode/
  visualstudio/
  rider/
samples/  tests/  docs/
```

## 12. Phases

| Phase | What it delivers | Done when |
|---|---|---|
| 0. Spike (built) | parser + lowering for `Counter.csxm`, compiled by hand, a renderer with no diffing | the counter works in a browser |
| 1. Compiler (built) | full markup grammar, error recovery, `#line` maps, `Fibra.Sdk`, rules-of-hooks analyzers | errors in `dotnet build` point at `.csxm` lines; the parser corpus tests pass |
| 2. Reconciler (built) | fibers, keys, every hook in 4.1, events, refs, contexts (4.5), HTML safety (5.5), `ErrorBoundary` (5.6), `Fibra.Browser` (5.7), `Portal` (5.10), components as values (2.4), culture (5.8) | a TodoMVC sample; the reconciler passes ports of React's key and order tests |
| 3. Language server (built) | completion, hover, definition, references, rename, diagnostics in VS Code | every row of 9.2 works on the samples |
| Concurrent rendering (built) | `UseTransition`, `UseDeferredValue`, interruptible rendering (4.6, 7) | randomly interrupted transitions end up like updates that were never interrupted |
| 4. NuGet (built) | a sample library package used from a sample app; SourceLink go to definition | `dotnet add package` and then `<Acme.Card>` works with no other step |
| Testing (built) | `Fibra.Testing`: rendering in memory, queries, user actions (10) | the example in section 10 passes; the Todo sample has tests |
| Lazy loading (built) | `[Lazy]` components with generated proxies, `<Suspense>` for code, `Preload()` (5.11) | a lazy component in `samples/Lazy` loads its assembly on first render |
| Visual Studio (built) | the language server in Visual Studio (9.3) | what works in VS Code works there |
| Rider (built) | the language server in Rider (9.3) | what works in VS Code works there |
| 5. Later | Suspense for data (5.9), hot reload with Fast Refresh semantics (hook state kept while the hook signature is unchanged), server-side rendering, DevTools | |

## 13. Decisions

| Question | Decision | Where |
|---|---|---|
| File extension | `.csxm` | 2.1 |
| Number formatting in text children | current culture; a project can switch to invariant | 3.4 |
| Where hooks live | static methods in classes, recognized by duck typing on the `Use` prefix; no interface | 4.4 |
| Conditional rendering | the ternary; no `&&` extension | 3.4 |
| Top-level functions that don't return `Node` | error CSX0302 | 2.2 |
| State setters | a value or an updater: `Setter<T>` takes a value, `.Update(…)` takes an updater, and the lowering rewrites `setX(lambda)` on tracked `UseState` names; no async updaters; analyzer CSX1303 for stale values in three risky shapes | 4.1 |
| Children | `Node` is a C# 15 union; a child lowers to `Html.Child(expr)`, so lists convert and ternaries can mix kinds | 3.4, 5.1 |
| Event handlers | a union, `Handler<E>`, filled through overloads: `onClick={x}` lowers to `Html.onClick.Of(x)` | 5.3 |
| `bool` children | compile error; no conversion to `Node` | 3.4 |
| Concurrent rendering | one tree and a journal to undo changes, not React's two trees; all transitions render together | 4.6, 7 |
| Async transitions | a method, `startTransition.Async(…)`, because a delegate has no overloads | 4.6 |
| Async data and Suspense for data | later; a `UseTask` hook preferred over async components | 5.9 |
| Components as values | `X.Component`, a `Component<TProps>`; uppercase tags lower to `X.Create(…)` for both types and values; not `typeof` | 2.4 |
| Portals | built-in `<Portal target={…}>`, like React's `createPortal` | 5.10 |
| `[Lazy]` and `<Suspense>` for code | built | 5.11 |
| Styles | CSS Modules: `X.module.css` becomes the class `XStyles` with constants; not Blazor's scope attributes, which can't be passed to a child component | 5.12 |
| Routing | an optional package, `Fibra.Router`, that the app template includes; not part of Core or Dom; no route table | 5.13 |
| A lambda as children | allowed when the `children` parameter is a delegate type; lowers to the `children:` argument | 2.3 |
| How tags lower | a generated static `Create` method per component, so generic type arguments are inferred | 6.3 |
| Forwarding remaining props | a typed `[Rest]` parameter; spreads follow JSX's source order | 2.3, 3.3 |
| Entry point | plain `Program.cs` with `App.Create()`; a `Program.csxm` can come later if people ask | 5.2 |
| HTML and prop names that are C# keywords | written plainly in markup; the generated C# adds `@` | 3.3 |
| Contexts | a context is a type: `<ThemeContext value={…}>` and `ThemeContext.Use()`; a default is required | 4.5 |
| Default accessibility of components | `internal` | 2.3 |
| Nullable prop that must be passed | `[RequiredProp]` | 2.3 |
| Component and type name clashes | separate namespaces by convention; diagnostic CSX0304 | 2.3 |
| Markup after `)` and in initializers | a cast needs parentheses, `(Node)(<div/>)`, and CSX0009 says so; initializers allow markup | 3.1 |
| HTML safety | text always escaped; raw HTML warns; `javascript:` URLs blocked | 5.5 |
| Error boundaries | built-in `ErrorBoundary`; also catches async effects | 5.6 |
| Browser APIs | `Fibra.Browser`, generated from `lib.dom.d.ts` | 5.7 |
| Culture | from `navigator.language` | 5.8 |
| Duplicate diagnostics in the IDE | signatures only in design-time builds | 9.3 |
| Refactoring started in `.cs` files | known limitation | 9.3 |
| MSBuild logger | turned on by a `Directory.Build.rsp` from the templates | 9.4 |
| Refs into components | a `Ref<T>? @ref` parameter, as in React 19 | 2.3 |
| Rendering with React, or compiling to JavaScript | no; it would be a worse TSX | 1 |
| Prop defaults | C# compile-time constants, applied inside the component | 2.3 |
| What counts as a hook | `Use[A-Z]*`, static, not an extension method, in an assembly that references `Fibra.Core` | 4.3 |
| `async` effects without a token | a `Func<Task>` overload | 4.1 |
