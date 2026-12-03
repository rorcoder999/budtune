using System.Buffers.Binary;
using System.Text;
using BudTune.Protocol.Commands;
using BudTune.Protocol.Messages;

namespace BudTune.Protocol.Features;

/// <summary>A custom EQ stored on the buds: id (4 and up), name, and the six bands with gains in dB.</summary>
public sealed record CustomEq(int Id, string Name, IReadOnlyList<(int Hz, int GainDb)> Bands)
{
    /// <summary>
    /// The name exactly as the buds stored it (the phone may store non-ASCII text). When set, applying the EQ sends
    /// these bytes back unchanged, so BudTune never renames an EQ.
    /// </summary>
    public byte[]? NameBytes { get; init; }
}

/// <summary>
/// The buds' own EQ (docs/protocol.md §2.2): four presets by id, and custom EQs applied with their full band data.
/// Creating, saving and deleting custom EQs is not confirmed and not offered.
/// </summary>
public static class OnboardEq
{
    public const int OriginalSound = 0, DeepBass = 1, Serenade = 2, ClearBass = 3;
    public const int MinGainDb = -6, MaxGainDb = 6;
    public const int FirstCustomId = 4, LastCustomId = 15;
    public const int MaxNameLength = 32;

    /// <summary>The six band frequencies realme Link uses, in order.</summary>
    public static IReadOnlyList<int> Bands { get; } = [62, 250, 1000, 4000, 8000, 16000];

    private const byte OpApply = 0x02;
    private const byte RangeLow = 0xFA, RangeHigh = 0x06;

    public static string PresetName(int id) => id switch
    {
        OriginalSound => "Original sound",
        DeepBass => "Deep Bass",
        Serenade => "Serenade",
        ClearBass => "Clear Bass",
        _ => $"Custom {id}",
    };

    public static (ushort Code, byte[] Payload) Request() => ((ushort)CommandCode.EqModeReq, []);

    /// <summary>EqModeRet <c>00 id</c>: 0–3 a preset, 4 and up a custom EQ.</summary>
    public static int ParseCurrent(ReadOnlySpan<byte> payload)
    {
        if (payload.Length < 2) throw new ProtocolException($"EQ mode reply {Convert.ToHexString(payload)}");
        if (payload[0] != 0) throw new ProtocolException($"EQ mode status 0x{payload[0]:x2}");
        return payload[1];
    }

    public static (ushort Code, byte[] Payload) SetPreset(int id) =>
        id is >= OriginalSound and <= ClearBass
            ? ((ushort)CommandCode.EqPresetSet, [(byte)id])
            : throw new ArgumentOutOfRangeException(nameof(id), id, "presets are 0–3; custom EQs go through ApplyCustom");

    public static (ushort Code, byte[] Payload) RequestCustom() => ((ushort)CommandCode.CustomEqReq, []);

    /// <summary>CustomEqRet: status, count, then per EQ: flag, fa 06, id, name length, name, band count, (Hz u16 LE, gain s8)….</summary>
    public static IReadOnlyList<CustomEq> ParseCustom(ReadOnlySpan<byte> payload)
    {
        if (payload.Length < 2) throw new ProtocolException($"custom EQ reply too short ({payload.Length} bytes)");
        if (payload[0] != 0) throw new ProtocolException($"custom EQ status 0x{payload[0]:x2}");
        var list = new List<CustomEq>();
        var pos = 2;
        for (var i = 0; i < payload[1]; i++)
        {
            if (!TryReadBody(payload, pos + 1, out var eq, out var next))
                throw new ProtocolException($"custom EQ entry {i} malformed");
            list.Add(eq);
            pos = next;
        }
        return list;
    }

    /// <summary>Applies a custom EQ (realme Link's selection and its live slider edits). Gains must stay within ±6 dB.</summary>
    public static (ushort Code, byte[] Payload) ApplyCustom(CustomEq eq)
    {
        if (eq.Id is < FirstCustomId or > LastCustomId)
            throw new ArgumentOutOfRangeException(nameof(eq), eq.Id, $"custom EQ ids are {FirstCustomId}–{LastCustomId}");
        byte[] name;
        if (eq.NameBytes is { } raw)
        {
            if (raw.Length is 0 or > MaxNameLength || raw.Any(b => b is < 0x20 or 0x7F))
                throw new ArgumentOutOfRangeException(nameof(eq), eq.Name, "name must be 1–32 bytes without control characters");
            name = raw;
        }
        else
        {
            name = Encoding.ASCII.GetBytes(eq.Name);
            if (name.Length is 0 or > MaxNameLength || eq.Name.Any(c => c is < ' ' or > '~'))
                throw new ArgumentOutOfRangeException(nameof(eq), eq.Name, "name must be 1–32 printable ASCII characters");
        }
        if (eq.Bands.Count != Bands.Count || eq.Bands.Select(b => b.Hz).Where((hz, i) => hz != Bands[i]).Any())
            throw new ArgumentOutOfRangeException(nameof(eq), "bands must be exactly 62, 250, 1k, 4k, 8k, 16k Hz");
        if (eq.Bands.Any(b => b.GainDb is < MinGainDb or > MaxGainDb))
            throw new ArgumentOutOfRangeException(nameof(eq), $"gains must be {MinGainDb}…{MaxGainDb} dB");

        var buf = new List<byte> { OpApply, RangeLow, RangeHigh, (byte)eq.Id, (byte)name.Length };
        buf.AddRange(name);
        buf.Add((byte)Bands.Count);
        foreach (var (hz, gain) in eq.Bands)
        {
            buf.Add((byte)(hz & 0xFF));
            buf.Add((byte)(hz >> 8));
            buf.Add(unchecked((byte)(sbyte)gain));
        }
        return ((ushort)CommandCode.CustomEqSet, buf.ToArray());
    }

    /// <summary>True when the payload is exactly an "apply" that <see cref="ApplyCustom"/> could have produced.</summary>
    internal static bool IsValidApply(ReadOnlySpan<byte> p)
    {
        if (p.Length < 1 || p[0] != OpApply) return false;
        if (!TryReadBody(p, 1, out var eq, out var end) || end != p.Length) return false;
        try { ApplyCustom(eq); return true; }
        catch (ArgumentOutOfRangeException) { return false; }
    }

    private static bool TryReadBody(ReadOnlySpan<byte> p, int pos, out CustomEq eq, out int end)
    {
        eq = null!;
        end = pos;
        if (pos + 4 > p.Length || p[pos] != RangeLow || p[pos + 1] != RangeHigh) return false;
        int id = p[pos + 2], nameLen = p[pos + 3];
        pos += 4;
        if (pos + nameLen + 1 > p.Length) return false;
        var nameBytes = p.Slice(pos, nameLen).ToArray();
        pos += nameLen;
        int bandCount = p[pos++];
        if (pos + 3 * bandCount > p.Length) return false;
        var bands = new List<(int, int)>(bandCount);
        for (var b = 0; b < bandCount; b++, pos += 3)
            bands.Add((BinaryPrimitives.ReadUInt16LittleEndian(p[pos..]), (sbyte)p[pos + 2]));
        eq = new CustomEq(id, Encoding.UTF8.GetString(nameBytes), bands) { NameBytes = nameBytes };
        end = pos;
        return true;
    }
}
