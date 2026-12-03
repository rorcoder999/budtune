using BudTune.Protocol.Commands;
using BudTune.Protocol.Features;

namespace BudTune.Protocol.Safety;

/// <summary>
/// The brick-safety gate (spec §2, §6.1): a frame is written only when its command was seen sent by realme Link to
/// the Air 5 AND its payload has a shape realme Link sent, with values inside realme Link's ranges
/// (docs/protocol.md §2, §5). Everything else is refused before a byte leaves the PC. There is no firmware command
/// on this list.
/// </summary>
public static class SendPolicy
{
    /// <summary>The four MiscConfig reads realme Link sent, exactly (no subsets).</summary>
    private static readonly byte[][] MiscReads = [MiscToggles.RealmeLinkRead, [0x01, 0x06], [0x01, 0x1b], [0x01, 0x26]];

    private static readonly Dictionary<ushort, Func<byte[], bool>> Rules = new()
    {
        // reads
        [(ushort)CommandCode.BatteryReq] = p => p.Length == 0,
        [(ushort)CommandCode.FirmwareReq] = p => p.Length == 0,
        [(ushort)CommandCode.EqModeReq] = p => p.Length == 0,
        [(ushort)CommandCode.CustomEqReq] = p => p.Length == 0,
        [(ushort)CommandCode.BassLevelReq] = p => p.Length == 0,
        [(ushort)CommandCode.AncConfigReq] = p => p.Length == 2 && p[0] is 0x01 or 0x02 && p[1] == 0x01,
        [(ushort)CommandCode.TouchConfigReq] = p => Touch.IsRequest(p),
        [(ushort)CommandCode.MiscConfigReq] = p => MiscReads.Any(r => r.AsSpan().SequenceEqual(p)),
        // writes
        [(ushort)CommandCode.AncConfigSet] = p => p.Length == 3 && p[0] == 0x01 && p[1] == 0x01 && NoiseControl.WireValues.Contains(p[2]),
        [(ushort)CommandCode.MiscConfigSet] = p => p.Length == 2 && Enum.IsDefined((MiscToggle)p[0]) && p[1] <= 1,
        [(ushort)CommandCode.BassLevelSet] = p => BassLevel.IsValidSet(p),
        [(ushort)CommandCode.VolumeEnhancerSet] = p => p.Length == 1 && p[0] <= 1,
        [(ushort)CommandCode.EqPresetSet] = p => p.Length == 1 && p[0] <= OnboardEq.ClearBass,
        [(ushort)CommandCode.CustomEqSet] = p => OnboardEq.IsValidApply(p),
        [(ushort)CommandCode.TouchConfigSet] = p => p.Length == 5 && p[0] == 0x01 && Enum.IsDefined((TouchSide)p[1]) && p[2] == 0x01
                                                    && p[3] == (byte)TouchGesture.DoubleTap && Touch.WritableActions.Contains((TouchAction)p[4]),
    };

    public static IReadOnlySet<ushort> AllowedCodes { get; } = Rules.Keys.ToHashSet();

    public static void EnsureAllowed(ushort code, ReadOnlySpan<byte> payload)
    {
        if (!Rules.TryGetValue(code, out var rule) || !rule(payload.ToArray())) throw new UnsafeCommandException(code);
    }
}
