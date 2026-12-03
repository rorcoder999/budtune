using BudTune.Protocol.Commands;
using BudTune.Protocol.Messages;

namespace BudTune.Protocol.Features;

/// <summary>Noise-control modes. AncLow/Normal/High/Adaptive are realme Link's Mild/Moderate/Max/Smart.</summary>
public enum NoiseMode { Off, Transparency, AncLow, AncNormal, AncHigh, AncAdaptive }

/// <summary>Noise control (docs/protocol.md §2.2): AncConfig key 01, length 01, one mode byte.</summary>
public static class NoiseControl
{
    private const byte Key = 0x01;

    private static readonly Dictionary<NoiseMode, byte> Values = new()
    {
        [NoiseMode.Off] = 0x01,
        [NoiseMode.Transparency] = 0x02,
        [NoiseMode.AncLow] = 0x04,
        [NoiseMode.AncHigh] = 0x08,
        [NoiseMode.AncNormal] = 0x10,
        [NoiseMode.AncAdaptive] = 0x20,
    };

    /// <summary>The wire values realme Link sends, for the send policy.</summary>
    public static IReadOnlyCollection<byte> WireValues => Values.Values;

    public static (ushort Code, byte[] Payload) Request() => ((ushort)CommandCode.AncConfigReq, [Key, 0x01]);

    public static (ushort Code, byte[] Payload) Set(NoiseMode mode) =>
        Values.TryGetValue(mode, out var v)
            ? ((ushort)CommandCode.AncConfigSet, [Key, 0x01, v])
            : throw new ArgumentOutOfRangeException(nameof(mode), mode, "not a mode realme Link offers");

    /// <summary>AncConfigRet payload <c>00 01 01 mode</c>; null for a value realme Link never used.</summary>
    public static NoiseMode? Parse(ReadOnlySpan<byte> payload)
    {
        if (payload.Length < 4 || payload[1] != Key) throw new ProtocolException($"noise reply {Convert.ToHexString(payload)}");
        if (payload[0] != 0) throw new ProtocolException($"noise status 0x{payload[0]:x2}");
        return FromWire(payload[3]);
    }

    public static NoiseMode? FromWire(byte value)
    {
        foreach (var (mode, v) in Values) if (v == value) return mode;
        return null;
    }
}
