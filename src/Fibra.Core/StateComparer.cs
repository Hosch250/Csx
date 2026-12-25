namespace Fibra;

/// <summary>Comparers for UseState and UseReducer (spec 4.2).</summary>
public static class StateComparer
{
    /// <summary>Counts every set as a change, also of the same object. For state that is changed in place, such as a List.</summary>
    public static AlwaysChangedComparer<T> AlwaysChanged<T>() => AlwaysChangedComparer<T>.Instance;
}

/// <summary>From StateComparer.AlwaysChanged. A type of its own, so that CSX1301 can recognize it, also in a variable.</summary>
public sealed class AlwaysChangedComparer<T> : IEqualityComparer<T>
{
    internal static readonly AlwaysChangedComparer<T> Instance = new();

    private AlwaysChangedComparer() { }

    public bool Equals(T? x, T? y) => false;
    public int GetHashCode(T value) => 0;
}
