namespace BudTune.Protocol.Messages;

/// <summary>A reply that does not match the expected layout or reports a non-zero status.</summary>
public sealed class ProtocolException(string message) : Exception(message);
