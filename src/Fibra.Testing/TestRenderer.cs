namespace Fibra.Testing;

/// <summary>Projects that reference Fibra.Testing can call this without the class name.</summary>
public static class TestRenderer
{
    /// <summary>Shows a component on a page of its own, in memory.</summary>
    public static TestScreen Render(Node? node) => new TestScreen().Render(node);
}
