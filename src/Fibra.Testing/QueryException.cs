namespace Fibra.Testing;

/// <summary>A query found no element, or several where it should find one.</summary>
public sealed class QueryException(string message) : Exception(message);
