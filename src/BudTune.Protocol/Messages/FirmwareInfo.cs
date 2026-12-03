using System.Text;

namespace BudTune.Protocol.Messages;

/// <summary>FIRMWARE_RET payload: status, one byte, then ASCII "part,type,version,..." (optionally NUL-terminated).</summary>
public sealed record FirmwareInfo(string Raw, string Version)
{
    public static FirmwareInfo Parse(ReadOnlySpan<byte> payload)
    {
        if (payload.Length < 2) throw new ProtocolException($"firmware payload too short ({payload.Length} bytes)");
        if (payload[0] != 0) throw new ProtocolException($"firmware status 0x{payload[0]:x2}");

        var text = payload[2..];
        if (text.Length > 0 && text[^1] == 0) text = text[..^1];
        var raw = Encoding.ASCII.GetString(text).Trim();

        var parts = raw.Split(',');
        if (parts.Length % 3 != 0) return new FirmwareInfo(raw, raw);

        var byPart = new string?[3];
        for (var i = 0; i < parts.Length; i += 3)
        {
            if (parts[i + 1] != "2") continue; // type 2 = firmware
            if (int.TryParse(parts[i], out var part) && part is >= 1 and <= 3)
                byPart[part - 1] = parts[i + 2];
        }

        var version = new List<string>();
        foreach (var p in byPart)
        {
            if (p is null) continue;
            version.Add(p);
            if (p.Contains('.')) break; // realme repeats an already-dotted version
        }
        return new FirmwareInfo(raw, version.Count > 0 ? string.Join('.', version) : raw);
    }
}
