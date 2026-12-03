namespace BudTune.Protocol.Safety;

/// <summary>Thrown before anything is written when a command is not on the confirmed allow-list.</summary>
public sealed class UnsafeCommandException(ushort code)
    : Exception($"Command 0x{code:x4} is not confirmed safe for the realme Buds Air 5 and was not sent.")
{
    public ushort Code { get; } = code;
}
