using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using BudTune.Protocol.Commands;
using BudTune.Protocol.Framing;

namespace BudTune.Protocol.Diagnostics;

/// <summary>One line of a frame log / test-vector file.</summary>
public sealed record FrameLogLine(DateTimeOffset Time, string Dir, OppoFrame Frame, byte[] Raw, int? Burst);

/// <summary>
/// JSONL format shared by BudProbe, SnoopDecode and the vector tests:
/// {"t","dir","flags","code","name","seq","payload","raw"[,"burst"]}.
/// </summary>
public static class FrameLog
{
    private static readonly JsonSerializerOptions Json = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static string ToJson(DateTimeOffset time, string dir, OppoFrame frame, int? burst = null)
    {
        var sb = new StringBuilder("{");
        sb.Append("\"t\":").Append(JsonSerializer.Serialize(time.ToString("yyyy-MM-dd'T'HH:mm:ss.fffzzz", CultureInfo.InvariantCulture), Json));
        sb.Append(",\"dir\":").Append(JsonSerializer.Serialize(dir, Json));
        sb.Append(",\"flags\":").Append(frame.Flags.ToString(CultureInfo.InvariantCulture));
        sb.Append(",\"code\":\"0x").Append(frame.Code.ToString("x4", CultureInfo.InvariantCulture)).Append('"');
        var name = CommandCodes.NameOf(frame.Code);
        sb.Append(",\"name\":").Append(name is null ? "null" : JsonSerializer.Serialize(name, Json));
        sb.Append(",\"seq\":").Append(frame.Seq.ToString(CultureInfo.InvariantCulture));
        sb.Append(",\"payload\":\"").Append(Convert.ToHexStringLower(frame.Payload)).Append('"');
        sb.Append(",\"raw\":\"").Append(Convert.ToHexStringLower(FrameCodec.EncodeFrame(frame))).Append('"');
        if (burst is not null) sb.Append(",\"burst\":").Append(burst.Value.ToString(CultureInfo.InvariantCulture));
        return sb.Append('}').ToString();
    }

    public static FrameLogLine Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var r = doc.RootElement;
        var frame = new OppoFrame(
            r.GetProperty("flags").GetUInt16(),
            ushort.Parse(r.GetProperty("code").GetString()![2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture),
            r.GetProperty("seq").GetByte(),
            Convert.FromHexString(r.GetProperty("payload").GetString()!));
        int? burst = r.TryGetProperty("burst", out var b) ? b.GetInt32() : null;
        return new FrameLogLine(
            DateTimeOffset.Parse(r.GetProperty("t").GetString()!, CultureInfo.InvariantCulture),
            r.GetProperty("dir").GetString()!,
            frame,
            Convert.FromHexString(r.GetProperty("raw").GetString()!),
            burst);
    }
}
