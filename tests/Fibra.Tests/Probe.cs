namespace Fibra.Tests;

/// <summary>A component whose body a test writes as a lambda.</summary>
internal sealed class Probe : IComponent<Probe.Props>
{
    public sealed record Props(Func<Node?> Body) : PropsBase;

    public static Node? Render(Props props) => props.Body();
    public static Element Create(Func<Node?> body, object? key = null) => new ComponentElement<Probe, Props>(new(body), key);
}

/// <summary>Shows its name and a counter, and logs when it mounts and unmounts.</summary>
internal sealed class Item : IComponent<Item.Props>
{
    public sealed record Props(string Name, List<string>? Log) : PropsBase;

    public static Node? Render(Props props)
    {
        var (count, setCount) = State.UseState(0);
        State.UseLayoutEffect(() =>
        {
            props.Log?.Add("mount " + props.Name);
            return () => props.Log?.Add("unmount " + props.Name);
        }, Deps.Once);
        return Html.button(new() { onClick = Html.onClick.Of(() => setCount.Update(c => c + 1)) }, count == 0 ? props.Name : $"{props.Name}{count}");
    }

    public static Element Create(string name, List<string>? log = null, object? key = null) =>
        new ComponentElement<Item, Props>(new(name, log), key);
}
