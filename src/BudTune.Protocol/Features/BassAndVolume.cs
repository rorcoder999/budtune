using BudTune.Protocol.Commands;
using BudTune.Protocol.Messages;

namespace BudTune.Protocol.Features;

/// <summary>Dynamic bass level, −5…+5 (docs/protocol.md §2.2). The payload carries its own range header <c>fb 05</c>.</summary>
public static class BassLevel
{
    public const int Min = -5, Max = 5;
    private const byte RangeLow = 0xFB, RangeHigh = 0x05;

    public static (ushort Code, byte[] Payload) Request() => ((ushort)CommandCode.BassLevelReq, []);

    public static (ushort Code, byte[] Payload) Set(int level) =>
        level is >= Min and <= Max
            ? ((ushort)CommandCode.BassLevelSet, [RangeLow, RangeHigh, unchecked((byte)(sbyte)level)])
            : throw new ArgumentOutOfRangeException(nameof(level), level, $"realme Link offers {Min}…{Max}");

    /// <summary>BassLevelRet payload <c>00 fb 05 level</c>.</summary>
    public static int Parse(ReadOnlySpan<byte> payload)
    {
        if (payload.Length < 4) throw new ProtocolException($"bass level reply {Convert.ToHexString(payload)}");
        if (payload[0] != 0) throw new ProtocolException($"bass level status 0x{payload[0]:x2}");
        var level = (sbyte)payload[3];
        return level is >= Min and <= Max ? level : throw new ProtocolException($"bass level {level} outside {Min}…{Max}");
    }

    internal static bool IsValidSet(ReadOnlySpan<byte> p) =>
        p.Length == 3 && p[0] == RangeLow && p[1] == RangeHigh && (sbyte)p[2] is >= Min and <= Max;
}

/// <summary>Volume enhancer on/off (docs/protocol.md §2.2). Its state read is not confirmed, so there is no Request.</summary>
public static class VolumeEnhancer
{
    public static (ushort Code, byte[] Payload) Set(bool on) => ((ushort)CommandCode.VolumeEnhancerSet, [on ? (byte)1 : (byte)0]);
}
