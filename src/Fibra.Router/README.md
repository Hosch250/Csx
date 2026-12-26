# Fibra.Router

Part of [Fibra](https://github.com/Hosch250/Fibra): React-style components in C#, with markup in `.csxm` files, running in the browser on .NET WebAssembly.

This adds pages and links. The address chooses the page, with a C# `switch`:

```csharp
Node App() => (
  <Router>
    <nav><Link to="/">Home</Link> <Link to="/orders">Orders</Link></nav>
    <CurrentPage/>
  </Router>
);

Node CurrentPage() => Routing.UseAddress().Segments switch {
  [] => <HomePage/>,
  ["orders", var id] => <OrderPage id={id}/>,
  _ => <NotFoundPage/>
};
```

Add it to an app with `dotnet add package Fibra.Router`.

[The guide](https://github.com/Hosch250/Fibra/blob/main/docs/guide.md#pages-and-links) has the details.
