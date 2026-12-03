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
    public static (ushort Code, byte[] Payload) Request(params MiscToggle[] toggles)
    {
        if (toggles.Length == 0) throw new ArgumentException("ask for at least one toggle", nameof(toggles));
        foreach (var t in toggles)
            if (!Enum.IsDefined(t)) throw new ArgumentOutOfRangeException(nameof(toggles), t, "unknown toggle");
        return ((ushort)CommandCode.MiscConfigReq, [(byte)toggles.Length, .. toggles.Select(t => (byte)t)]);
    }

    public static (ushort Code, byte[] Payload) Set(MiscToggle toggle, bool on) =>
        Enum.IsDefined(toggle)
            ? ((ushort)CommandCode.MiscConfigSet, [(byte)toggle, on ? (byte)1 : (byte)0])
            : throw new ArgumentOutOfRangeException(nameof(toggle), toggle, "unknown toggle");

    /// <summary>
    /// MiscConfigRet: status, count, then (key, value) pairs. Keys the buds do not support come back as junk pairs
    /// (§2.3), so only known keys with a 0/1 value are kept, first occurrence wins.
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
