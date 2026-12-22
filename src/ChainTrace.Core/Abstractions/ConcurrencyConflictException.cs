namespace ChainTrace.Core.Abstractions;

/// <summary>Someone else changed the row since it was read. The caller must re-read and retry.</summary>
public sealed class ConcurrencyConflictException(string message, Exception? inner = null) : Exception(message, inner);
