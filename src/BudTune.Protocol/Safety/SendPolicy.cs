using BudTune.Protocol.Commands;

namespace BudTune.Protocol.Safety;

/// <summary>
/// Brick-safety gate (spec §2, §6.1): only commands confirmed on the Air 5 may be sent.
/// Phase 0 allows the two read-only queries.
/// </summary>
public static class SendPolicy
{
    public static IReadOnlySet<ushort> AllowedCodes { get; } = new HashSet<ushort>
    {
        (ushort)CommandCode.BatteryReq,
        (ushort)CommandCode.FirmwareReq,
    };

    public static void EnsureAllowed(ushort code)
    {
        if (!AllowedCodes.Contains(code)) throw new UnsafeCommandException(code);
    }
}
