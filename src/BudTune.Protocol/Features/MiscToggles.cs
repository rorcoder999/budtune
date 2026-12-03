using BudTune.Protocol.Commands;
using BudTune.Protocol.Messages;

namespace BudTune.Protocol.Features;

/// <summary>On/off settings carried by MiscConfig; the value is the key byte (docs/protocol.md §2.2).</summary>
public enum MiscToggle : byte
{
    AutoPlayPause = 0x04,
    GameMode = 0x06,
    AutoAnswer = 0x08,
    EnhanceVoices = 0x09,
    WindNoiseReduction = 0x1A,
    DynamicBass = 0x1D,
}

public static class MiscToggles
{
    /// <summary>
    /// realme Link's own MiscConfig read, byte for byte: a count and 16 keys. BudTune sends only this (and never a
    /// subset), so every read it makes is one the buds have answered for realme Link (docs/protocol.md §2.1).
    /// </summary>
    public static readonly byte[] RealmeLinkRead = [0x10, 0x07, 0x06, 0x04, 0x05, 0x0b, 0x08, 0x11, 0x13, 0x18, 0x09, 0x1a, 0x0c, 0x1d, 0x1b, 0x36, 0x26];

    public static (ushort Code, byte[] Payload) Request() => ((ushort)CommandCode.MiscConfigReq, RealmeLinkRead.ToArray());

    public static (ushort Code, byte[] Payload) Set(MiscToggle toggle, bool on) =>
        Enum.IsDefined(toggle)
            ? ((ushort)CommandCode.MiscConfigSet, [(byte)toggle, on ? (byte)1 : (byte)0])
            : throw new ArgumentOutOfRangeException(nameof(toggle), toggle, "unknown toggle");

    /// <summary>
    /// MiscConfigRet: status, count, then (key, value) pairs. The count is the requested one (16) but only 13 pairs
    /// follow, then a few unrelated bytes (§2.3), so only known keys with a 0/1 value are kept, first occurrence wins.
    /// </summary>
    public static IReadOnlyDictionary<MiscToggle, bool> Parse(ReadOnlySpan<byte> payload)
    {
        if (payload.Length < 2) throw new ProtocolException($"misc reply too short ({payload.Length} bytes)");
        if (payload[0] != 0) throw new ProtocolException($"misc status 0x{payload[0]:x2}");
        var result = new Dictionary<MiscToggle, bool>();
        var count = payload[1];
        for (int i = 0, pos = 2; i < count && pos + 1 < payload.Length; i++, pos += 2)
        {
            var key = (MiscToggle)payload[pos];
            var value = payload[pos + 1];
            if (Enum.IsDefined(key) && value <= 1 && !result.ContainsKey(key)) result[key] = value == 1;
        }
        return result;
    }
}
